using Craft.AspNetCore.Results;
using Craft.Catalog.Data;
using Craft.Catalog.Interactive.Models;
using Craft.Core.Abstractions;
using Craft.Core.Results;
using Craft.Permissions;
using Craft.MultiTenant;
using Microsoft.EntityFrameworkCore;
using IResult = Microsoft.AspNetCore.Http.IResult;

namespace Craft.Catalog.Browser;

internal static class BrowserAdministration
{
    private const int PageSize = 5;

    public static void MapBrowserAdministration(this RouteGroupBuilder browser)
    {
        browser.MapGet("/administration/accounts", AccountsAsync).RequireTenant();
        browser.MapGet("/administration/roles", RolesAsync).RequireTenant();
        browser.MapGet("/tenants", TenantsAsync).RequireTenant();
    }

    private static async Task<IResult> AccountsAsync(int? page, IPermissionEvaluator evaluator,
        ICurrentTenant<long> tenant, CatalogSecurityContext database, TimeProvider clock, CancellationToken token)
    {
        if (page is < 1 or > 10000)
            return Results.BadRequest();

        PermissionAccess? access = await evaluator.GetAccessAsync(PermissionScope.Tenant, token);
        if (access?.Scope != PermissionScope.Tenant || !tenant.TryGetId(out long tenantId)
            || !(access.Permissions.Contains(PermissionCatalog.ManageRoles) || access.Permissions.Contains(PermissionCatalog.AssignRoles)))
            return Results.Forbid();

        long now = clock.GetUtcNow().UtcTicks;
        CatalogAccount[] accounts = await (from membership in database.Memberships.AsNoTracking()
                                          join account in database.Users.AsNoTracking() on membership.UserId equals account.Id
                                          where membership.TenantId == tenantId && membership.IsActive
                                              && (membership.ExpiresAtUtcTicks == null || membership.ExpiresAtUtcTicks > now)
                                              && account.IsActive && !account.IsDeleted
                                          orderby account.Id
                                          select new CatalogAccount(account.Id, account.UserName ?? string.Empty))
            .Skip(((page ?? 1) - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(token);

        return Results.Ok(new AccountPage(accounts.Take(PageSize).ToArray(), accounts.Length > PageSize));
    }

    private static async Task<IResult> RolesAsync(int? page, long? userId, IPermissionAdministration<long> admin, CancellationToken token)
    {
        if (page is < 1 or > 10000)
            return Results.BadRequest();

        Result<IReadOnlyList<RoleDefinition>> roles = await admin.ListRolesAsync(token);
        if (roles.IsFailure)
            return roles.ToHttpResult();

        IReadOnlyList<Guid> assigned = [];
        if (userId is { } id)
        {
            Result<IReadOnlyList<Guid>> userRoles = await admin.ListUserRolesAsync(id, token);
            if (userRoles.IsFailure)
                return userRoles.ToHttpResult();

            assigned = userRoles.Value;
        }

        RoleDefinition[] items = roles.Value.Skip(((page ?? 1) - 1) * PageSize).Take(PageSize + 1).ToArray();
        RoleDefinition[] visible = items.Take(PageSize).ToArray();
        return Results.Ok(new RolePage(visible, visible.Where(role => assigned.Contains(role.Id)).Select(role => role.Id).ToArray(),
            items.Length > PageSize));
    }

    private static async Task<IResult> TenantsAsync(ICurrentUser<long> user, CatalogSecurityContext database,
        TimeProvider clock, CancellationToken token)
    {
        if (!user.IsAuthenticated || !user.TryGetId(out long userId))
            return Results.Forbid();

        long now = clock.GetUtcNow().UtcTicks;
        CatalogTenant[] tenants = await (from membership in database.Memberships.AsNoTracking()
                                         join tenant in database.Tenants.AsNoTracking() on membership.TenantId equals tenant.Id
                                         where membership.UserId == userId && membership.IsActive && tenant.IsActive
                                             && (membership.ExpiresAtUtcTicks == null || membership.ExpiresAtUtcTicks > now)
                                         orderby tenant.Identifier
                                         select new CatalogTenant(tenant.Identifier)).Take(10).ToArrayAsync(token);
        return Results.Ok(tenants);
    }
}
