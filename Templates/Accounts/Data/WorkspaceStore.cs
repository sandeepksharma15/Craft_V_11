using Craft.Blazor.Application;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using System.Security.Claims;
using CraftDesk.Administration;
using CraftWorkspace;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CraftDesk.Data;

internal sealed class WorkspaceStore : IOrderStore, IPagedInboxStore, IDisposable
{
    private readonly IServiceScopeFactory _scopes;
    private readonly AuthenticationStateProvider _authentication;
    private readonly AccessPolicy _access;
    private readonly WorkspaceDefaults _defaults;
    private readonly IConfiguration _configuration;
    public OrderFeatures Features { get; private set; } = default!;
    private Task<AuthenticationState> _state;

    public WorkspaceStore(IServiceScopeFactory scopes, AuthenticationStateProvider authentication,
        AccessPolicy access, WorkspaceDefaults defaults, IConfiguration configuration)
    {
        _scopes = scopes;
        _access = access;
        _defaults = defaults;
        _configuration = configuration;
        _authentication = authentication;
        _state = authentication.GetAuthenticationStateAsync();
        authentication.AuthenticationStateChanged += UpdateIdentity;
    }

    private void UpdateIdentity(Task<AuthenticationState> state) => _state = state;

    public void Dispose() => _authentication.AuthenticationStateChanged -= UpdateIdentity;

    private sealed record InboxStats(long Through, long Unread);

    public Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token) => LoadPageAsync(null, token);

    public Task<WorkspaceSnapshot?> LoadBeforeAsync(long before, CancellationToken token)
        => LoadPageAsync(before, token);

    private async Task<WorkspaceSnapshot?> LoadPageAsync(long? before, CancellationToken token)
    {
        AuthenticationState state = await _state;
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
        string? role = await directory.RoleAsync(state.User, token);
        if (!_access.Allows(role, AccessPolicy.Workspace))
            return null;

        string id = state.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Features = await FeaturesAsync(db, id, token);
        WorkspaceSettings settings = await SettingsAsync(db, token);
        Appearance appearance = await db.Database.SqlQuery<Appearance>($"""
            SELECT Dark, Compact, Language FROM Appearance WHERE Scope = {_access.Scope} AND Account = {id}
            """).SingleOrDefaultAsync(token) ?? new Appearance();
        if (!_defaults.Allows(appearance.Language))
            appearance = appearance with { Language = null };
        IQueryable<WorkOrder> orders = Owned(db, id);
        WorkOrder[] recent = await orders.OrderByDescending(order => order.Number).Take(25).ToArrayAsync(token);
        const int limit = 25;
        InboxStats stats = await db.Database.SqlQuery<InboxStats>($"""
            SELECT COALESCE(MAX(Id), 0) AS Through, COUNT(CASE WHEN Seen = 0 THEN 1 END) AS Unread
            FROM Inbox WHERE Scope = {_access.Scope} AND Account = {id}
            """).SingleAsync(token);
        InboxItem[] inbox = await db.Database.SqlQuery<InboxItem>($"""
            SELECT Id, Message, Seen, NULL AS Source FROM Inbox
            WHERE Scope = {_access.Scope} AND Account = {id} AND Id <= {stats.Through}
              AND Id < {before ?? long.MaxValue} ORDER BY Id DESC LIMIT {limit + 1}
            """).ToArrayAsync(token);

        string[] permissions = _access.Catalog.Definitions.Where(item => _access.Allows(role, item.Code))
            .Select(item => item.Code).ToArray();
        byte[] identity = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new[] { _access.Scope, id });
        var snapshot = new WorkspaceSnapshot(settings, appearance, inbox.Take(limit).ToArray(), permissions)
        {
            Window = new InboxWindow(stats.Through, stats.Unread, inbox.Length > limit ? inbox[limit - 1].Id : null),
            PreferenceScope = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(identity))
        };
        return WorkModule.Summarize(snapshot, recent,
            await orders.LongCountAsync(order => !order.Completed, token), await orders.LongCountAsync(token));
    }

    private IQueryable<WorkOrder> Owned(ApplicationDbContext db, string id)
        => db.Database.SqlQuery<WorkOrder>($"""
            SELECT Number, Subject, Team, Completed, Revision FROM WorkOrders
            WHERE Scope = {_access.Scope} AND Account = {id}
            """);

    private async Task<IQueryable<WorkOrder>> AuthorizedOrdersAsync(IServiceProvider services, CancellationToken token)
    {
        ClaimsPrincipal user = (await _state).User;
        AccessDirectory directory = services.GetRequiredService<AccessDirectory>();
        if (!await directory.CanAsync(user, AccessPolicy.Workspace, token))
            throw new UnauthorizedAccessException();

        return Owned(services.GetRequiredService<ApplicationDbContext>(), user.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    public async Task<WorkOrder[]> ReportAsync(bool? completed, int limit, CancellationToken token)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        IQueryable<WorkOrder> orders = await AuthorizedOrdersAsync(scope.ServiceProvider, token);
        if (completed.HasValue)
            orders = orders.Where(order => order.Completed == completed.Value);

        return await orders.OrderByDescending(order => order.Number).Take(limit).ToArrayAsync(token);
    }

    public async Task<WorkOrder?> FindAsync(long number, CancellationToken token)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        IQueryable<WorkOrder> orders = await AuthorizedOrdersAsync(scope.ServiceProvider, token);
        return await orders.SingleOrDefaultAsync(order => order.Number == number, token);
    }

    public async Task<Page<WorkOrder>> ReadAsync(GridRequest request, CancellationToken token)
    {
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        IQueryable<WorkOrder> orders = WorkModule.Filter(await AuthorizedOrdersAsync(scope.ServiceProvider, token), request);
        var page = new PageInfo(request.Page, request.PageSize, await orders.LongCountAsync(token));
        return new Page<WorkOrder>(await WorkModule.Window(orders, request, page).ToArrayAsync(token), page);
    }

    public async Task<bool> ApplyAsync(WorkspaceChange change, CancellationToken token)
    {
        AuthenticationState state = await _state;
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);

        if (!await directory.CanAsync(state.User, AccessPolicy.Workspace, token))
            return false;

        string id = state.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        switch (change)
        {
            case SetFeatureLimit update:
                if (!await directory.CanAsync(state.User, AccessPolicy.Configure, token)
                    || !(await FeaturesAsync(db, id, token)).Accepts(update.Value))
                    return false;

                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO FeatureHistory (Scope, Code, Percentage, Actor, ChangedUtc)
                    VALUES ({_access.Scope}, {update.Value.Code}, {update.Value.Percentage}, {id}, {DateTimeOffset.UtcNow.ToString("O")})
                    """, token);
                break;
            case SaveAppearance preferences when _defaults.Allows(preferences.Value.Language):
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO Appearance (Scope, Account, Dark, Compact, Language)
                    VALUES ({_access.Scope}, {id}, {preferences.Value.Dark}, {preferences.Value.Compact}, {preferences.Value.Language})
                    ON CONFLICT (Scope, Account) DO UPDATE SET Dark = excluded.Dark, Compact = excluded.Compact,
                        Language = excluded.Language
                    """, token);
                break;
            case MarkRead read:
                await db.Database.ExecuteSqlAsync($"""
                    UPDATE Inbox SET Seen = 1 WHERE Scope = {_access.Scope} AND Account = {id} AND Id <= {read.Through}
                    """, token);
                break;
            case SaveSettings configuration when SettingsDraft.Valid(configuration.Value)
                && _defaults.Allows(configuration.Value.Language):
                if (!await directory.CanAsync(state.User, AccessPolicy.Configure, token))
                    return false;

                WorkspaceSettings settings = configuration.Value;
                WorkspaceSettings current = await SettingsAsync(db, token);
                if (current.Revision != settings.Revision)
                    return false;

                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO WorkspaceSettings (Scope, Name, Announcement, Intake, Revision, Language)
                    VALUES ({_access.Scope}, {settings.Name}, {settings.Announcement}, {settings.Intake}, 1, {settings.Language})
                    ON CONFLICT (Scope) DO UPDATE SET Name = excluded.Name, Announcement = excluded.Announcement,
                        Intake = excluded.Intake, Language = excluded.Language, Revision = WorkspaceSettings.Revision + 1
                    """, token);
                break;
            case CompleteOrders batch when batch.Valid:
                if (!(await FeaturesAsync(db, id, token)).Batch.Decision.Available)
                    return false;

                string keys = System.Text.Json.JsonSerializer.Serialize(batch.Keys);
                int count = await db.Database.ExecuteSqlAsync($"""
                    UPDATE WorkOrders SET Completed = 1, Revision = Revision + 1
                    WHERE Scope = {_access.Scope} AND Account = {id} AND (Number, Revision) IN
                        (SELECT json_extract(value, '$.Number'), json_extract(value, '$.Revision') FROM json_each({keys}))
                    """, token);
                if (count != batch.Keys.Length)
                    return false;

                string summary = $"Completed {count} selected work orders.";
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO Inbox (Scope, Account, Message) VALUES ({_access.Scope}, {id}, {summary})
                    """, token);
                break;
            case DeleteOrder delete:
                int removed = await db.Database.ExecuteSqlAsync($"""
                    DELETE FROM WorkOrders WHERE Scope = {_access.Scope} AND Account = {id}
                        AND Number = {delete.Number} AND Revision = {delete.Revision}
                    """, token);
                if (removed != 1)
                    return false;

                string message = $"Work order #{delete.Number} deleted";
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO Inbox (Scope, Account, Message) VALUES ({_access.Scope}, {id}, {message})
                    """, token);
                break;
            case SaveOrder order when OrderDraft.Valid(order.Value):
                if (!await SaveOrderAsync(db, id, order.Value, token))
                    return false;
                break;
            default:
                return false;
        }

        await transaction.CommitAsync(token);
        return true;
    }

    private async Task<OrderFeatures> FeaturesAsync(ApplicationDbContext db, string id, CancellationToken token)
    {
        FeatureLimit[] limits = await db.Database.SqlQuery<FeatureLimit>($"""
            SELECT Code, Percentage, Revision FROM FeatureHistory
            WHERE Scope = {_access.Scope} AND Revision IN (
                SELECT MAX(Revision) FROM FeatureHistory WHERE Scope = {_access.Scope} GROUP BY Code
            )
            """).ToArrayAsync(token);
        return OrderFeatures.Resolve(_configuration, _access.Scope, id, true, limits);
    }

    private async Task<WorkspaceSettings> SettingsAsync(ApplicationDbContext db, CancellationToken token)
        => await db.Database.SqlQuery<WorkspaceSettings>($"""
            SELECT Name, Announcement, Intake, Revision, Language FROM WorkspaceSettings WHERE Scope = {_access.Scope}
            """).SingleOrDefaultAsync(token) ?? _defaults.CreateSettings("CraftStarter");

    private async Task<bool> SaveOrderAsync(ApplicationDbContext db, string id, WorkOrder order, CancellationToken token)
    {
        long number = order.Number;
        string action;
        if (number == 0)
        {
            if (!(await SettingsAsync(db, token)).Intake
                || !(await FeaturesAsync(db, id, token)).Create.Decision.Available)
                return false;

            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO WorkOrders (Scope, Account, Subject, Team)
                VALUES ({_access.Scope}, {id}, {order.Subject}, {order.Team})
                """, token);
            number = await db.Database.SqlQueryRaw<long>("SELECT last_insert_rowid() AS Value").SingleAsync(token);
            action = "created";
        }
        else
        {
            int changed = await db.Database.ExecuteSqlAsync($"""
                UPDATE WorkOrders SET Subject = {order.Subject}, Team = {order.Team},
                    Completed = {order.Completed}, Revision = Revision + 1
                WHERE Scope = {_access.Scope} AND Account = {id} AND Number = {number} AND Revision = {order.Revision}
                """, token);
            if (changed != 1)
                return false;

            action = order.Completed ? "completed" : "updated";
        }

        string message = $"Work order #{number} {action} · {order.Subject}";
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO Inbox (Scope, Account, Message) VALUES ({_access.Scope}, {id}, {message})
            """, token);
        return true;
    }
}
