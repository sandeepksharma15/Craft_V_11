using System.Security.Claims;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using CraftDesk.Administration;
using CraftDesk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using DomainRow = global::__Namespace__.__Entity__;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service(IServiceScopeFactory scopes, AccessPolicy access)
{
    private async Task<IQueryable<__Entity__Dto>> OwnedAsync(IServiceProvider services, ClaimsPrincipal user, CancellationToken token)
    {
        if (!await services.GetRequiredService<AccessDirectory>().CanAsync(user, "__Key__.read", token))
            throw new UnauthorizedAccessException();

        string owner = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
        ApplicationDbContext db = services.GetRequiredService<ApplicationDbContext>();
        return db.Database.SqlQuery<__Entity__Dto>($"""
            SELECT Id, Revision, __Select__ FROM [Module___Entity__]
            WHERE Scope = {access.Scope} AND Account = {owner}
            """);
    }

    public async Task<__Entity__Dto?> FindAsync(ClaimsPrincipal user, long id, CancellationToken token)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IQueryable<__Entity__Dto> rows = await OwnedAsync(scope.ServiceProvider, user, token);
        return await rows.SingleOrDefaultAsync(row => row.Id == id, token);
    }

    public async Task<Page<__Entity__Dto>> ListAsync(ClaimsPrincipal user, GridRequest request, CancellationToken token)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IQueryable<__Entity__Dto> source = await OwnedAsync(scope.ServiceProvider, user, token);
        IQueryable<__Entity__Dto> rows = __Entity__Query.Filter(source, request);
        var page = new PageInfo(request.Page, request.PageSize, await rows.LongCountAsync(token));
        return new Page<__Entity__Dto>(await __Entity__Query.Window(rows, request, page).ToArrayAsync(token), page);
    }

    public async Task<bool> SaveAsync(ClaimsPrincipal user, long id, long revision, __Entity__Draft? draft, CancellationToken token)
    {
        if (id < 0 || (id == 0 ? revision != 0 || draft is null : revision <= 0) || (draft is not null && !draft.Valid()))
            return false;

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
        string? role = await scope.ServiceProvider.GetRequiredService<AccessDirectory>().RoleAsync(user, token);
        if (!access.Allows(role, "__Key__.read") || !access.Allows(role, "__Key__.write"))
            return false;

        string owner = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
        int changed;
        if (draft is null)
            changed = await db.Database.ExecuteSqlAsync($"""
                DELETE FROM [Module___Entity__] WHERE Scope = {access.Scope} AND Account = {owner}
                    AND Id = {id} AND Revision = {revision}
                """, token);
        else
        {
            DomainRow row = draft.ToEntity(id, revision);
            changed = id == 0
                ? await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO [Module___Entity__] (Scope, Account, __Names__)
                    VALUES ({access.Scope}, {owner}, __Insert__)
                    """, token)
                : await db.Database.ExecuteSqlAsync($"""
                    UPDATE [Module___Entity__] SET __Update__, Revision = Revision + 1
                    WHERE Scope = {access.Scope} AND Account = {owner} AND Id = {id} AND Revision = {revision}
                    """, token);
        }

        if (changed != 1)
            return false;

        await transaction.CommitAsync(token);
        return true;
    }
}
