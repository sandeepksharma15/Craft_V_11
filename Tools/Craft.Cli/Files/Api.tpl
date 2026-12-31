using System.Security.Claims;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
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
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:long:min(1)}", async (long id, ClaimsPrincipal user, __Entity__Service service, CancellationToken token) =>
            await service.FindAsync(user, id, token) is { } row ? Results.Ok(row) : Results.NotFound());
        group.MapPost("/", (ClaimsPrincipal user, __Entity__Draft draft, __Entity__Service service, CancellationToken token) =>
            SaveAsync(service, user, 0, 0, draft, token)).RequireAuthorization("__Key__.write");
        group.MapPut("/{id:long:min(1)}", (long id, long revision, ClaimsPrincipal user, __Entity__Draft draft,
            __Entity__Service service, CancellationToken token) =>
            SaveAsync(service, user, id, revision, draft, token)).RequireAuthorization("__Key__.write");
        group.MapDelete("/{id:long:min(1)}", (long id, long revision, ClaimsPrincipal user, __Entity__Service service, CancellationToken token) =>
            SaveAsync(service, user, id, revision, null, token)).RequireAuthorization("__Key__.write");
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal user, __Entity__Service service, CancellationToken token,
        string? search = null, string? sort = null, bool descending = false, string? field = null, string? filter = null,
        int page = 1, int size = 25)
    {
        if ((field is null) != (filter is null))
            return Results.BadRequest();

        var filters = new Dictionary<string, string>();
        if (field is not null)
            filters.Add(field, filter!);

        var request = new GridRequest(page, size, search ?? "", [], filters, sort is null ? [] : [new GridSort(sort, descending)]);
        try
        {
            Page<__Entity__Dto> result = await service.ListAsync(user, request, token);
            return Results.Ok(new { result.Items, result.Pagination.TotalCount });
        }
        catch (ArgumentException)
        {
            return Results.BadRequest();
        }
    }

    private static async Task<IResult> SaveAsync(__Entity__Service service, ClaimsPrincipal user, long id, long revision,
        __Entity__Draft? draft, CancellationToken token)
    {
        if ((id != 0 && revision <= 0) || (draft is not null && !draft.Valid()))
            return Results.BadRequest();

        return await service.SaveAsync(user, id, revision, draft, token) ? Results.NoContent() : Results.Conflict();
    }
}
