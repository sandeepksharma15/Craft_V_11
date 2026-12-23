using System.Threading.RateLimiting;
using Craft.AspNetCore.Results;
using Craft.Core.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.IdentityEF.Security;

public static class SecurityEndpoints
{
    private const string SignInPolicy = "Craft.Security.SignIn";
    private const string RefreshPolicy = "Craft.Security.Refresh";

    internal static void AddSecurityRateLimits(IServiceCollection services)
        => services.AddRateLimiter(options =>
        {
            options.AddPolicy(SignInPolicy, new AttemptPolicy(10));
            options.AddPolicy(RefreshPolicy, new AttemptPolicy(30));
        });

    public static RouteGroupBuilder MapCraftSecurityEndpoints(this IEndpointRouteBuilder endpoints, string prefix = "/security")
    {
        RouteGroupBuilder group = endpoints.MapGroup(prefix);
        group.WithMetadata(new RequestSizeLimitAttribute(8192));
        group.MapPost("/sign-in", async (SecuritySignInRequest request, ISecurityLifecycle lifecycle, HttpContext context)
            => TokenResponse(context, await lifecycle.SignInAsync(request, context.RequestAborted)))
            .AllowAnonymous().RequireRateLimiting(SignInPolicy).Produces<IssuedIdentitySession>().ProducesProblem(401);
        group.MapPost("/refresh", async (SecurityRefreshRequest request, ISecurityLifecycle lifecycle, HttpContext context)
            => TokenResponse(context, await lifecycle.RefreshAsync(request, context.RequestAborted)))
            .AllowAnonymous().RequireRateLimiting(RefreshPolicy).Produces<IssuedIdentitySession>().ProducesProblem(401);
        group.MapPost("/sign-out", async (ISecurityLifecycle lifecycle, HttpContext context) =>
        {
            NoStore(context);
            await lifecycle.SignOutAsync(context.User, context.RequestAborted);
            return Results.NoContent();
        }).RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = Craft.Authentication.ServiceCollectionExtensions.Scheme })
            .Produces(204);

        return group;
    }

    private static Microsoft.AspNetCore.Http.IResult TokenResponse(HttpContext context, IssuedIdentitySession? session)
    {
        NoStore(context);
        return session is null
            ? Result.Failure(new Error("security.authentication_failed", "Authentication failed.", ErrorKind.Unauthorized)).ToHttpResult()
            : Results.Ok(session);
    }

    private sealed class AttemptPolicy(int permits) : IRateLimiterPolicy<string>
    {
        public RateLimitPartition<string> GetPartition(HttpContext context)
            => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                _ => new() { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

        public Func<OnRejectedContext, CancellationToken, ValueTask> OnRejected => (context, _) =>
        {
            NoStore(context.HttpContext);
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return ValueTask.CompletedTask;
        };
    }

    private static void NoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }
}
