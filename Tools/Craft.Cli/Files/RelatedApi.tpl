using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;

namespace CraftModules.__Entity__;

internal static class __Entity__Api
{
    internal static void Map(WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/modules/__Key__").RequireAuthorization("__Key__.read");
        group.AddEndpointFilter(async (context, next) =>
        {
            HttpContext http = context.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            if (!HttpMethods.IsGet(http.Request.Method)
                && !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http))
                return Results.BadRequest();

            try
            {
                return await next(context);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
        });

        group.MapGet("/token", (HttpContext http, IAntiforgery csrf) =>
            Results.Ok(csrf.GetAndStoreTokens(http).RequestToken));
        group.MapGet("/", (ClaimsPrincipal user, __Entity__Service service, CancellationToken token) =>
            service.ReadAsync(user, token));
        group.MapPost("/", ApplyAsync).RequireAuthorization("__Key__.write");
    }

    private static async Task<IResult> ApplyAsync(ClaimsPrincipal user, Change change,
        __Entity__Service service, CancellationToken token)
    {
        try
        {
            return Results.Ok(await service.ApplyAsync(user, change, token));
        }
        catch (RuleError error)
        {
            return error.Conflict ? Results.Conflict(error.Message) : Results.BadRequest(error.Message);
        }
    }
}
