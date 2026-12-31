using System.Security.Claims;
using System.Text.Json;
using CraftDesk.Administration;
using CraftDesk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service(IServiceScopeFactory scopes, AccessPolicy access)
{
    private async Task<List<Entry>> LoadAsync(ApplicationDbContext db, string owner, CancellationToken token)
    {
        List<string> documents = await db.Database.SqlQuery<string>($"""
            SELECT Document AS Value FROM [Module___Entity__]
            WHERE Scope = {access.Scope} AND Account = {owner}
            """).ToListAsync(token);
        return documents.Select(document => JsonSerializer.Deserialize<Entry>(document)!).ToList();
    }

    internal async Task<List<Entry>> ReadAsync(ClaimsPrincipal user, CancellationToken token)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        if (!await scope.ServiceProvider.GetRequiredService<AccessDirectory>().CanAsync(user, "__Key__.read", token))
            throw new UnauthorizedAccessException();

        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await LoadAsync(db, user.FindFirstValue(ClaimTypes.NameIdentifier)!, token);
    }

    internal async Task<Entry> ApplyAsync(ClaimsPrincipal user, Change change, CancellationToken token)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        ApplicationDbContext db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
        string? role = await scope.ServiceProvider.GetRequiredService<AccessDirectory>().RoleAsync(user, token);
        if (!access.Allows(role, "__Key__.read") || !access.Allows(role, "__Key__.write"))
            throw new UnauthorizedAccessException();

        string owner = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
        Entry row = Rules.Apply(await LoadAsync(db, owner, token), change, owner);
        string document = JsonSerializer.Serialize(row);
        string id = row.Id.ToString();
        int changed = change.Id == Guid.Empty
            ? await db.Database.ExecuteSqlAsync($"""
                INSERT INTO [Module___Entity__] (Scope, Account, Id, Revision, Document)
                VALUES ({access.Scope}, {owner}, {id}, {row.Revision}, {document})
                """, token)
            : await db.Database.ExecuteSqlAsync($"""
                UPDATE [Module___Entity__] SET Document = {document}, Revision = {row.Revision}
                WHERE Scope = {access.Scope} AND Account = {owner} AND Id = {id} AND Revision = {change.Revision}
                """, token);
        if (changed != 1)
            throw new RuleError("Record changed. Refresh and try again.", true);

        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM [Module___Entity___Links] WHERE Scope = {access.Scope} AND Account = {owner} AND Source = {id}
            """, token);
        foreach ((string field, string target) in Rules.Links(row))
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO [Module___Entity___Links] (Scope, Account, Source, Field, Target)
                VALUES ({access.Scope}, {owner}, {id}, {field}, {target})
                """, token);
        }

        await transaction.CommitAsync(token);
        return row;
    }
}
