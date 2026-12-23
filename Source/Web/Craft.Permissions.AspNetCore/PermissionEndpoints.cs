using Craft.AspNetCore.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Craft.Permissions;

public static class PermissionEndpoints
{
    /// <summary>Opt-in current-scope endpoints. Require tenant resolution on the group for tenant applications.</summary>
    public static RouteGroupBuilder MapCraftPermissionEndpoints<TUserKey>(this IEndpointRouteBuilder endpoints, string prefix)
        where TUserKey : notnull, IParsable<TUserKey>
    {
        RouteGroupBuilder group = endpoints.MapGroup(prefix).RequireAuthorization();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        group.MapGet("/snapshot", async (PermissionCatalog catalog, IPermissionEvaluator evaluator, CancellationToken token) =>
        {
            PermissionAccess? access = await evaluator.GetAccessAsync(cancellationToken: token);
            return access is null ? Results.Forbid() : Results.Ok(catalog.Snapshot(access.Scope, access.Revision, access.Permissions));
        });
        group.MapGet("/roles", async (IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.ListRolesAsync(token)).ToHttpResult());
        group.MapPost("/roles", async (RoleInput input, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.CreateRoleAsync(input, token)).ToHttpResult());
        group.MapPost("/roles/clone", async (RoleClone input, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.CloneRoleAsync(input, token)).ToHttpResult());
        group.MapPut("/roles/{roleId:guid}", async (Guid roleId, RoleUpdate input, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.UpdateRoleAsync(roleId, input, token)).ToHttpResult());
        group.MapDelete("/roles/{roleId:guid}", async (Guid roleId, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.DeactivateRoleAsync(roleId, token)).ToHttpResult());
        group.MapGet("/users/{userId}/roles", async (TUserKey userId, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.ListUserRolesAsync(userId, token)).ToHttpResult());
        group.MapPut("/users/{userId}/roles/{roleId:guid}", async (TUserKey userId, Guid roleId, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.AssignRoleAsync(userId, roleId, token)).ToHttpResult());
        group.MapDelete("/users/{userId}/roles/{roleId:guid}", async (TUserKey userId, Guid roleId, IPermissionAdministration<TUserKey> admin, CancellationToken token) =>
            (await admin.RevokeRoleAsync(userId, roleId, token)).ToHttpResult());
        return group;
    }
}
