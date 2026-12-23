using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Craft.Permissions;

public sealed record PermissionRequirement(string Code, PermissionScope Scope = PermissionScope.None, bool IsRole = false)
    : IAuthorizationRequirement;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequirePermissionAttribute(string code, PermissionScope scope = PermissionScope.None)
    : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(code, scope)];
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class RequireCraftRoleAttribute(string code, PermissionScope scope = PermissionScope.None)
    : AuthorizeAttribute, IAuthorizationRequirementData
{
    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [new PermissionRequirement(code, scope, true)];
}

internal sealed class PermissionHandler(IPermissionEvaluator evaluator, IHttpContextAccessor accessor) : IAuthorizationHandler
{
    public async Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (accessor.HttpContext is not HttpContext http || !ReferenceEquals(context.User, http.User)
            || !context.User.Identities.Any(identity => identity.IsAuthenticated))
            return;

        foreach (IGrouping<PermissionScope, PermissionRequirement> group in context.PendingRequirements
                     .OfType<PermissionRequirement>().GroupBy(requirement => requirement.Scope))
        {
            PermissionAccess? access = await evaluator.GetAccessAsync(group.Key, http.RequestAborted);
            if (access is null || (group.Key != PermissionScope.None && access.Scope != group.Key))
                continue;

            foreach (PermissionRequirement requirement in group)
            {
                bool allowed = requirement.IsRole
                    ? access.Roles.Contains(requirement.Code)
                    : access.Permissions.Contains(requirement.Code);

                if (allowed)
                    context.Succeed(requirement);
            }
        }
    }
}

public static class PermissionAuthorizationRegistration
{
    public static IServiceCollection AddCraftPermissionAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization();
        services.AddHttpContextAccessor();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAuthorizationHandler, PermissionHandler>());
        return services;
    }

    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string code, PermissionScope scope = PermissionScope.None)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new RequirePermissionAttribute(code, scope));

    public static TBuilder RequireCraftRole<TBuilder>(this TBuilder builder, string code, PermissionScope scope = PermissionScope.None)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new RequireCraftRoleAttribute(code, scope));
}
