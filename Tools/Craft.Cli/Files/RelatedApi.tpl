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
                return Results.Problem(statusCode: 400, detail: "Invalid request token.",
                    extensions: new Dictionary<string, object?> { ["code"] = "module.request" });

            try
            {
                return await next(context);
            }
            catch (RuleError error)
            {
                var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
                if (error.Conflict)
                    return Results.Problem(statusCode: 409, title: "Record conflict", detail: error.Message, extensions: extensions);

                var errors = new Dictionary<string, string[]> { [error.Field ?? ""] = [error.Message] };
                return Results.ValidationProblem(errors, detail: error.Message, extensions: extensions);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
        });

        group.MapGet("/token", (HttpContext http, IAntiforgery csrf) =>
            Results.Ok(csrf.GetAndStoreTokens(http).RequestToken));
        group.MapGet("/", (ClaimsPrincipal user, __Entity__Service service, CancellationToken token,
            string table, int page = 1, int size = 20, string search = "", string? sort = null, bool descending = false,
            bool archived = false, string? link = null, Guid? parent = null, Guid? id = null, string? owner = null) =>
                service.ReadAsync(user, new(table, page, size, search, sort, descending, archived, link, parent, id, owner), token));
        group.MapGet("/lookup", async (ClaimsPrincipal user, __Entity__Service service, CancellationToken token,
            string table, string search = "", int page = 1, string? owner = null) =>
        {
            ResultPage result = await service.ReadAsync(user, new(table, page, 20, search, Owner: owner), token);
            return Results.Ok(new { Items = result.Items.Select(row => new { row.Id, row.Label }), result.More });
        });
        group.MapGet("/balances", (ClaimsPrincipal user, __Entity__Service service, CancellationToken token,
            string table, int page = 1, int size = 20, string? owner = null) =>
                service.StockAsync(user, new(table, page, size, Owner: owner), token));
        group.MapGet("/history", (ClaimsPrincipal user, __Entity__Service service, CancellationToken token, int page = 1) =>
            service.HistoryAsync(user, page, token));
        group.MapGet("/grants", (ClaimsPrincipal user, __Entity__Service service, CancellationToken token, Guid warehouse, int page = 1) =>
            service.GrantsAsync(user, warehouse, page, token)).RequireAuthorization("__Key__.write");
        group.MapPost("/grants", async (ClaimsPrincipal user, Grant grant, __Entity__Service service, CancellationToken token) =>
        {
            await service.GrantAsync(user, grant, token);
            return Results.NoContent();
        }).RequireAuthorization("__Key__.write");
        group.MapPost("/", (ClaimsPrincipal user, Change change, __Entity__Service service, CancellationToken token) =>
            service.ApplyAsync(user, change, token)).RequireAuthorization("__Key__.write");
    }
}
