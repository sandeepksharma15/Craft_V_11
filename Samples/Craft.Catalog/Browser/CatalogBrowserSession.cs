using System.Globalization;
using System.Security.Claims;
using Craft.Blazor;
using Craft.Catalog.Interactive.Security;
using Craft.Catalog.Controllers;
using Craft.Catalog.Security;
using Craft.Identity.Models;
using Craft.MultiTenant;
using Craft.Permissions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Craft.Catalog.Browser;

internal static class CatalogBrowserSession
{
    public const string SessionClaim = BrowserAccessSnapshot.SessionClaim;
    private const string ExpirationClaim = "catalog.browser.expiration";

    public static Task PrepareCookieAsync(CookieSigningInContext context)
    {
        context.Properties.Items[SessionClaim] = Guid.NewGuid().ToString("N");
        context.Properties.ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(15);
        return Task.CompletedTask;
    }

    public static bool RestoreTicketClaims(CookieValidatePrincipalContext context)
    {
        if (context.Principal?.Identity is not ClaimsIdentity identity
            || !context.Properties.Items.TryGetValue(SessionClaim, out string? session)
            || !Guid.TryParseExact(session, "N", out _)
            || context.Properties.ExpiresUtc is not DateTimeOffset expiration
            || expiration <= DateTimeOffset.UtcNow)
            return false;

        foreach (Claim claim in identity.FindAll(SessionClaim).Concat(identity.FindAll(ExpirationClaim)).ToArray())
            identity.RemoveClaim(claim);

        identity.AddClaim(new Claim(SessionClaim, session));
        identity.AddClaim(new Claim(ExpirationClaim, expiration.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        return true;
    }

    public static bool IsCurrentAccount(CraftUser<long>? user)
        => user is { IsActive: true, IsDeleted: false, LockoutEnabled: true, TwoFactorEnabled: false };

    public static async Task<bool> ValidateCircuitAsync(IServiceScopeFactory scopes, ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true
            || !long.TryParse(principal.FindFirstValue(ExpirationClaim), NumberStyles.None, CultureInfo.InvariantCulture, out long expiration)
            || expiration <= DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            || !Guid.TryParseExact(principal.FindFirstValue(SessionClaim), "N", out _))
            return false;

        cancellationToken.ThrowIfCancellationRequested();
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
        IdentityOptions options = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;

        CraftUser<long>? user = await users.GetUserAsync(principal);
        if (!IsCurrentAccount(user) || await users.IsLockedOutAsync(user!))
            return false;

        string? stamp = principal.FindFirstValue(options.ClaimsIdentity.SecurityStampClaimType);
        if (!users.SupportsUserSecurityStamp || string.IsNullOrEmpty(stamp)
            || stamp != await users.GetSecurityStampAsync(user!))
            return false;

        IList<string> roles = await users.GetRolesAsync(user!);
        cancellationToken.ThrowIfCancellationRequested();
        return roles.ToHashSet(StringComparer.Ordinal).SetEquals(principal.FindAll(options.ClaimsIdentity.RoleClaimType).Select(c => c.Value));
    }

    // Applies to browser MVC actions as well as minimal endpoints, before model binding.
    public static async Task GuardBrowserApiAsync(HttpContext http, Func<Task> next)
    {
        if (!http.Request.Path.StartsWithSegments("/browser/api"))
        {
            await next();
            return;
        }

        if (http.User.Identity?.IsAuthenticated != true)
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        string? session = http.User.FindFirstValue(SessionClaim);
        if (string.IsNullOrEmpty(session)
            || !http.Request.Headers.TryGetValue(BrowserHttpMessageHandler.SessionHeader, out var expected)
            || expected.Count != 1 || expected[0] != session)
        {
            http.Response.StatusCode = StatusCodes.Status409Conflict;
            return;
        }

        if (!HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method))
        {
            if (!http.Request.Headers.ContainsKey(BrowserHttpMessageHandler.AntiforgeryHeader))
            {
                http.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            try
            {
                await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http);
            }
            catch (AntiforgeryValidationException)
            {
                http.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
        }

        await next();
    }

    public static void MapInteractiveApi(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder browser = endpoints.MapGroup("/browser/api/{tenant}").RequireAuthorization();
        browser.MapGet("/access", async (string tenant, HttpContext context, PermissionCatalog catalog,
            IPermissionEvaluator evaluator, IAntiforgery antiforgery, CancellationToken token) =>
        {
            PermissionAccess? access = await evaluator.GetAccessAsync(PermissionScope.Tenant, token);
            string? session = context.User.FindFirstValue(SessionClaim);
            string? userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (access?.Scope != PermissionScope.Tenant || string.IsNullOrEmpty(session) || string.IsNullOrEmpty(userId))
                return Results.Forbid();

            PermissionSnapshot snapshot = catalog.Snapshot(access.Scope, access.Revision, access.Permissions);
            AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(context);
            string[] roles = context.User.FindAll(ClaimTypes.Role).Select(role => role.Value).Distinct().ToArray();
            return Results.Ok(new BrowserAccessSnapshot(session, tenant, userId, context.User.Identity?.Name ?? string.Empty,
                roles, snapshot, tokens.RequestToken!));
        }).RequireTenant().RequirePermission(CatalogProductPermissions.Read);

        browser.MapPost("/approve", () => Results.NoContent())
            .RequireTenant().RequirePermission(CatalogProductPermissions.Read).RequirePermission(CatalogProductPermissions.Approve);

        browser.MapCraftPermissionEndpoints<long>("/permissions").RequireTenant();
        browser.MapBrowserAdministration();
        browser.MapCatalogFiles("/files");
        browser.MapCatalogNotifications("/notifications", browser: true);

        // Sign-out is account-scoped, even when the tenant membership has been revoked.
        browser.MapPost("/sign-out", async (SignInManager<CraftUser<long>> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });
    }
}

internal sealed class CatalogRevalidatingAuthenticationStateProvider(ILoggerFactory logger, IServiceScopeFactory scopes)
    : RevalidatingServerAuthenticationStateProvider(logger)
{
    protected override TimeSpan RevalidationInterval => TimeSpan.FromSeconds(15);

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken)
        => CatalogBrowserSession.ValidateCircuitAsync(scopes, authenticationState.User, cancellationToken);
}
