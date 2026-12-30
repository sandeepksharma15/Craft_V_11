using System.Security.Claims;
using CraftDesk.Administration;
using CraftWorkspace;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CraftDesk.Data;

internal sealed class WorkspaceStore : IWorkspaceStore, IDisposable
{
    private readonly IServiceScopeFactory _scopes;
    private readonly AuthenticationStateProvider _authentication;
    private readonly AccessPolicy _access;
    private Task<AuthenticationState> _state;

    public WorkspaceStore(IServiceScopeFactory scopes, AuthenticationStateProvider authentication, AccessPolicy access)
    {
        _scopes = scopes;
        _access = access;
        _authentication = authentication;
        _state = authentication.GetAuthenticationStateAsync();
        authentication.AuthenticationStateChanged += UpdateIdentity;
    }

    private void UpdateIdentity(Task<AuthenticationState> state) => _state = state;

    public void Dispose() => _authentication.AuthenticationStateChanged -= UpdateIdentity;

    public async Task<WorkspaceSnapshot?> LoadAsync(CancellationToken token)
    {
        AuthenticationState state = await _state;
        await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
        AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
        string? role = await directory.RoleAsync(state.User, token);
        if (!_access.Allows(role, AccessPolicy.Workspace))
            return null;

        string id = state.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        WorkspaceSettings settings = await SettingsAsync(db, token);
        Appearance appearance = await db.Database.SqlQuery<Appearance>($"""
            SELECT Dark, Compact FROM Appearance WHERE Scope = {_access.Scope} AND Account = {id}
            """).SingleOrDefaultAsync(token) ?? new Appearance();
        WorkOrder[] orders = await db.Database.SqlQuery<WorkOrder>($"""
            SELECT Number, Subject, Team, Completed, Revision FROM WorkOrders
            WHERE Scope = {_access.Scope} AND Account = {id} ORDER BY Number DESC
            """).ToArrayAsync(token);
        InboxItem[] inbox = await db.Database.SqlQuery<InboxItem>($"""
            SELECT Id, Message, Seen FROM Inbox
            WHERE Scope = {_access.Scope} AND Account = {id} ORDER BY Id DESC
            """).ToArrayAsync(token);

        return new WorkspaceSnapshot(settings, appearance, orders, inbox,
            _access.Allows(role, AccessPolicy.Configure),
            _access.Allows(role, AccessPolicy.ReadAudit));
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
            case SaveAppearance preferences:
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO Appearance (Scope, Account, Dark, Compact)
                    VALUES ({_access.Scope}, {id}, {preferences.Value.Dark}, {preferences.Value.Compact})
                    ON CONFLICT (Scope, Account) DO UPDATE SET Dark = excluded.Dark, Compact = excluded.Compact
                    """, token);
                break;
            case MarkRead read:
                await db.Database.ExecuteSqlAsync($"""
                    UPDATE Inbox SET Seen = 1 WHERE Scope = {_access.Scope} AND Account = {id} AND Id <= {read.Through}
                    """, token);
                break;
            case SaveSettings configuration when SettingsDraft.Valid(configuration.Value):
                if (!await directory.CanAsync(state.User, AccessPolicy.Configure, token))
                    return false;

                WorkspaceSettings settings = configuration.Value;
                WorkspaceSettings current = await SettingsAsync(db, token);
                if (current.Revision != settings.Revision)
                    return false;

                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO WorkspaceSettings (Scope, Name, Announcement, Intake, Revision)
                    VALUES ({_access.Scope}, {settings.Name}, {settings.Announcement}, {settings.Intake}, 1)
                    ON CONFLICT (Scope) DO UPDATE SET Name = excluded.Name, Announcement = excluded.Announcement,
                        Intake = excluded.Intake, Revision = WorkspaceSettings.Revision + 1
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

    private async Task<WorkspaceSettings> SettingsAsync(ApplicationDbContext db, CancellationToken token)
        => await db.Database.SqlQuery<WorkspaceSettings>($"""
            SELECT Name, Announcement, Intake, Revision FROM WorkspaceSettings WHERE Scope = {_access.Scope}
            """).SingleOrDefaultAsync(token) ?? new WorkspaceSettings("CraftStarter");

    private async Task<bool> SaveOrderAsync(ApplicationDbContext db, string id, WorkOrder order, CancellationToken token)
    {
        long number = order.Number;
        string action;
        if (number == 0)
        {
            if (!(await SettingsAsync(db, token)).Intake)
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
