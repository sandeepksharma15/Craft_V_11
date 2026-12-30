using System.Security.Claims;
using CraftDesk.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace CraftDesk.Administration;

public sealed record AccountRow(string Id, string Email, string Role, long Revision);

public sealed record AccessEvent(string ChangedUtc, string Actor, string Account, string PreviousRole, string Role);

public sealed record Overview(int Accounts, int Suspended, bool CanAssign, AccountRow[] Users, AccessEvent[] History);

public sealed class AccessDirectory(ApplicationDbContext database, AccessPolicy access,
    IOptions<IdentityOptions> identity)
{
    private IQueryable<AccountRow> Accounts => database.Database.SqlQuery<AccountRow>($"""
        SELECT u.Id, u.Email, COALESCE(h.Role, {access.DefaultRole}) AS Role, COALESCE(h.Revision, 0) AS Revision
        FROM AspNetUsers u
        LEFT JOIN AccessHistory h ON h.Revision = (
            SELECT MAX(Revision) FROM AccessHistory WHERE Scope = {access.Scope} AND Account = u.Id
        )
        WHERE u.EmailConfirmed = 1 AND u.Email IS NOT NULL
        """);

    public async Task<bool> CanAsync(ClaimsPrincipal principal, string permission, CancellationToken token)
        => access.Allows(await RoleAsync(principal, token), permission);

    internal async Task<string?> RoleAsync(ClaimsPrincipal principal, CancellationToken token)
    {
        string? id = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        string? stamp = principal.FindFirstValue(identity.Value.ClaimsIdentity.SecurityStampClaimType);
        if (principal.Identity?.IsAuthenticated != true || id is null || stamp is null)
            return null;

        ApplicationUser? account = await database.Users.AsNoTracking().SingleOrDefaultAsync(
            user => user.Id == id && user.SecurityStamp == stamp, token);
        if (account is null || (account.LockoutEnabled && account.LockoutEnd > DateTimeOffset.UtcNow))
            return null;

        return await Accounts.Where(user => user.Id == id).Select(user => user.Role).SingleOrDefaultAsync(token);
    }

    public async Task<Overview?> ReadAsync(ClaimsPrincipal principal, string? search, CancellationToken token)
    {
        string? role = await RoleAsync(principal, token);
        if (!access.Allows(role, AccessPolicy.ReadAudit))
            return null;

        IQueryable<AccountRow> members = Accounts.Where(user => user.Role != "unassigned");
        AccountRow[] users = [];
        if (access.Allows(role, AccessPolicy.ReadAccounts))
        {
            IQueryable<AccountRow> matches = members;
            if (!string.IsNullOrWhiteSpace(search))
                matches = matches.Where(user => user.Email.Contains(search) || user.Id == search);

            users = await matches.OrderBy(user => user.Email).Take(50).ToArrayAsync(token);
        }

        AccessEvent[] history = await database.Database.SqlQuery<AccessEvent>($"""
            SELECT ChangedUtc, Actor, Account, PreviousRole, Role FROM AccessHistory
            WHERE Scope = {access.Scope} ORDER BY Revision DESC LIMIT 50
            """).ToArrayAsync(token);

        return new Overview(await members.CountAsync(token),
            await members.CountAsync(user => user.Role == "suspended", token),
            access.Allows(role, AccessPolicy.Assign), users, history);
    }

    public async Task<bool> ChangeAsync(ClaimsPrincipal actor, string target, string role, long revision,
        CancellationToken token)
    {
        string? id = actor.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is null || id == target || !access.Delegable(role))
            return false;

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(token);
        if (!await CanAsync(actor, AccessPolicy.Assign, token))
            return false;

        AccountRow? account = await Accounts.SingleOrDefaultAsync(user => user.Id == target, token);
        if (account is null || !access.Delegable(account.Role) || account.Role == role || account.Revision != revision)
            return false;

        await RecordAsync(id, account, role, token);
        await transaction.CommitAsync(token);
        return true;
    }

    internal async Task ProvisionAsync(string id, string role, CancellationToken token)
    {
        if (!access.Catalog.Roles.Any(item => item.Code == role))
            throw new InvalidOperationException("Unknown role.");

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(token);
        AccountRow account = await Accounts.SingleOrDefaultAsync(user => user.Id == id, token)
            ?? throw new InvalidOperationException("A confirmed account ID is required.");
        if (account.Role == role)
            return;

        await RecordAsync("operator", account, role, token);
        await transaction.CommitAsync(token);
    }

    private Task RecordAsync(string actor, AccountRow target, string role, CancellationToken token)
        => database.Database.ExecuteSqlAsync($"""
            INSERT INTO AccessHistory (Scope, Account, Actor, PreviousRole, Role)
            VALUES ({access.Scope}, {target.Id}, {actor}, {target.Role}, {role})
            """, token);
}
