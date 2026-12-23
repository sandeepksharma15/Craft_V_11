using System.Security.Claims;
using Craft.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class PermissionHandlerTests
{
    [Fact]
    public async Task Authorization_UsesOneAuthoritativeAccessPerScopeWithoutCachingBetweenChecks()
    {
        CountingEvaluator evaluator = new();
        evaluator.Access[PermissionScope.Tenant] = new(PermissionScope.Tenant, "revision", ["orders.read"], ["orders.viewer"]);
        evaluator.Access[PermissionScope.Platform] = new(PermissionScope.Platform, "revision", ["platform.audit"], []);

        using ServiceProvider provider = Host(evaluator);
        using IServiceScope scope = provider.CreateScope();
        IAuthorizationService authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        IHttpContextAccessor accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        ClaimsPrincipal user = AuthenticatedUser();
        DefaultHttpContext http = new() { User = user };
        accessor.HttpContext = http;

        IAuthorizationRequirement[] requirements =
        [
            new PermissionRequirement("orders.read", PermissionScope.Tenant),
            new PermissionRequirement("orders.update", PermissionScope.Tenant),
            new PermissionRequirement("orders.viewer", PermissionScope.Tenant, true),
            new PermissionRequirement("platform.audit", PermissionScope.Platform)
        ];

        AuthorizationResult denied = await authorization.AuthorizeAsync(user, http, requirements);
        Assert.False(denied.Succeeded);
        Assert.Equal(1, evaluator.Calls[PermissionScope.Tenant]);
        Assert.Equal(1, evaluator.Calls[PermissionScope.Platform]);

        evaluator.Access[PermissionScope.Tenant] = new(PermissionScope.Tenant, "revision2", ["orders.read", "orders.update"], ["orders.viewer"]);
        AuthorizationResult allowed = await authorization.AuthorizeAsync(user, http, requirements);
        Assert.True(allowed.Succeeded);
        Assert.Equal(2, evaluator.Calls[PermissionScope.Tenant]);
        Assert.Equal(2, evaluator.Calls[PermissionScope.Platform]);

        evaluator.Access[PermissionScope.Tenant] = new(PermissionScope.Platform, "wrong-scope", ["orders.read", "orders.update"], ["orders.viewer"]);
        Assert.False((await authorization.AuthorizeAsync(user, http, requirements)).Succeeded);
        evaluator.Access.Remove(PermissionScope.Tenant);
        Assert.False((await authorization.AuthorizeAsync(user, http, requirements)).Succeeded);
        accessor.HttpContext = null;
    }

    [Fact]
    public async Task Authorization_RejectsDifferentOrUnauthenticatedHttpPrincipal()
    {
        CountingEvaluator evaluator = new();
        evaluator.Access[PermissionScope.Tenant] = new(PermissionScope.Tenant, "revision", ["orders.read"], []);
        using ServiceProvider provider = Host(evaluator);
        using IServiceScope scope = provider.CreateScope();
        IAuthorizationService authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        IHttpContextAccessor accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        ClaimsPrincipal user = AuthenticatedUser();
        IAuthorizationRequirement[] requirements = [new PermissionRequirement("orders.read", PermissionScope.Tenant)];

        Assert.False((await authorization.AuthorizeAsync(user, null, requirements)).Succeeded);

        DefaultHttpContext http = new() { User = user };
        accessor.HttpContext = http;
        Assert.False((await authorization.AuthorizeAsync(AuthenticatedUser(), http, requirements)).Succeeded);

        http.User = new ClaimsPrincipal(new ClaimsIdentity());
        Assert.False((await authorization.AuthorizeAsync(http.User, http, requirements)).Succeeded);
        Assert.Empty(evaluator.Calls);
        accessor.HttpContext = null;
    }

    private static ServiceProvider Host(CountingEvaluator evaluator)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<IPermissionEvaluator>(evaluator);
        services.AddCraftPermissionAuthorization();
        return services.BuildServiceProvider();
    }

    private static ClaimsPrincipal AuthenticatedUser()
        => new(new ClaimsIdentity([new Claim("sub", "1")], "test"));

    private sealed class CountingEvaluator : IPermissionEvaluator
    {
        public Dictionary<PermissionScope, PermissionAccess> Access { get; } = [];

        public Dictionary<PermissionScope, int> Calls { get; } = [];

        public Task<PermissionAccess?> GetAccessAsync(PermissionScope scope = PermissionScope.None,
            CancellationToken cancellationToken = default)
        {
            Calls[scope] = Calls.GetValueOrDefault(scope) + 1;
            return Task.FromResult(Access.GetValueOrDefault(scope));
        }
    }
}
