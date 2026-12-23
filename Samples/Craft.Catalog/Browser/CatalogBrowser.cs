using System.Threading.RateLimiting;
using Craft.Catalog.Security;
using Craft.Catalog.Interactive.Components;
using Craft.Blazor;
using Craft.Identity.Models;
using Craft.MultiTenant;
using Craft.Permissions;
using MudBlazor.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Browser;

/// <summary>Static SSR browser integration for the isolated Catalog TestServer.</summary>
internal static class CatalogBrowser
{
    public static void AddCatalogBrowser(this IServiceCollection services)
    {
        services.AddRazorComponents().AddInteractiveServerComponents().AddInteractiveWebAssemblyComponents();
        services.AddScoped<AuthenticationStateProvider, CatalogRevalidatingAuthenticationStateProvider>();
        services.AddCascadingAuthenticationState();
        services.AddMudServices();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAntiforgery(options =>
        {
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.HeaderName = BrowserHttpMessageHandler.AntiforgeryHeader;
        });
        services.AddAuthentication().AddIdentityCookies();
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/browser/sign-in";
            options.Cookie.Name = "__Host-CatalogBrowser";
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(15);
            options.SlidingExpiration = false;
            options.Events.OnSigningIn = CatalogBrowserSession.PrepareCookieAsync;
            options.Events.OnValidatePrincipal = ValidateCookieAsync;
            options.Events.OnRedirectToLogin = context =>
            {
                if (context.Request.Path.StartsWithSegments("/browser/api") || context.Request.Path.StartsWithSegments("/_blazor"))
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                else
                    context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        services.AddRateLimiter(options => options.AddFixedWindowLimiter("Catalog.BrowserSignIn", limiter =>
        {
            limiter.PermitLimit = 10;
            limiter.Window = TimeSpan.FromMinutes(1);
            limiter.QueueLimit = 0;
        }));
        services.AddSingleton<ITenantIdentifierSource, BrowserTenantSource>();
    }

    public static void MapCatalogBrowser(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapRazorComponents<CatalogBrowserApp>()
            .AddInteractiveServerRenderMode().AddInteractiveWebAssemblyRenderMode()
            .AddAdditionalAssemblies(typeof(AccessPanel).Assembly);
        endpoints.MapInteractiveApi();
        RouteGroupBuilder sessions = endpoints.MapGroup("/browser/session")
            .WithMetadata(new RequestSizeLimitAttribute(8192));

        // Interactive Razor routing supplies a GET fallback; preserve the POST-only session contract.
        sessions.MapMethods("/sign-in", [HttpMethods.Get, HttpMethods.Head], RejectSessionGet).AllowAnonymous();
        sessions.MapMethods("/sign-out", [HttpMethods.Get, HttpMethods.Head], RejectSessionGet).AllowAnonymous();
        sessions.MapPost("/sign-in", SignInAsync).AllowAnonymous().RequireRateLimiting("Catalog.BrowserSignIn");
        sessions.MapPost("/sign-out", async ([FromForm] IFormCollection _, SignInManager<CraftUser<long>> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/browser/sign-in");
        }).RequireAuthorization();

        endpoints.MapPost("/browser/approve/{tenant}", ([FromForm] IFormCollection _) => Results.NoContent())
            .RequireTenant().RequirePermission(CatalogProductPermissions.Approve);
    }

    private static IResult RejectSessionGet(HttpContext context)
    {
        context.Response.Headers.Allow = HttpMethods.Post;
        return Results.StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    private static async Task<IResult> SignInAsync([FromForm] string userName, [FromForm] string password, [FromForm] string? tenant,
        UserManager<CraftUser<long>> users, SignInManager<CraftUser<long>> signIn)
    {
        tenant ??= "main";
        if (tenant is not ("main" or "other") || string.IsNullOrWhiteSpace(userName) || userName.Length > 256
            || string.IsNullOrEmpty(password) || password.Length > 1024)
            return Results.BadRequest();

        CraftUser<long>? user = await users.FindByNameAsync(userName);
        if (user is not { IsActive: true, IsDeleted: false, LockoutEnabled: true, TwoFactorEnabled: false })
            return Results.Unauthorized();

        Microsoft.AspNetCore.Identity.SignInResult result = await signIn.PasswordSignInAsync(user, password, isPersistent: false, lockoutOnFailure: true);
        return result.Succeeded ? Results.LocalRedirect($"/browser/catalog/{tenant}") : Results.Unauthorized();
    }

    private static async Task ValidateCookieAsync(CookieValidatePrincipalContext context)
    {
        await SecurityStampValidator.ValidatePrincipalAsync(context);
        if (context.Principal is not { } principal)
            return;

        UserManager<CraftUser<long>> users = context.HttpContext.RequestServices.GetRequiredService<UserManager<CraftUser<long>>>();
        CraftUser<long>? user = await users.GetUserAsync(principal);
        if (!CatalogBrowserSession.IsCurrentAccount(user) || await users.IsLockedOutAsync(user!)
            || !CatalogBrowserSession.RestoreTicketClaims(context))
            context.RejectPrincipal();

        // Retain the original finite-lived ticket rather than renewing on each stamp check.
        context.ShouldRenew = false;
    }

    private sealed class BrowserTenantSource : ITenantIdentifierSource
    {
        private readonly ClaimTenantIdentifierSource _claims = new("catalog_tenant");

        public string? GetIdentifier(HttpContext context)
            => context.Request.Path.StartsWithSegments("/browser")
                ? context.Request.RouteValues["tenant"] as string
                : _claims.GetIdentifier(context);
    }
}
