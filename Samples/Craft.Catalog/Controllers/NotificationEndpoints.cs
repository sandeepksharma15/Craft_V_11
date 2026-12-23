using System.Text.Encodings.Web;
using System.Text.Json;
using Craft.Catalog.Data;
using Craft.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Craft.Catalog.Controllers;

internal static class NotificationEndpoints
{
    internal static void MapCatalogNotifications(this IEndpointRouteBuilder endpoints, string prefix = "/api/v1/catalog/notifications", bool browser = false)
    {
        RouteGroupBuilder group = endpoints.MapGroup(prefix);
        group.RequireTenant();
        group.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(context);
        });

        group.MapGet("/", async (INotificationInbox<long> inbox, bool? includeRead, int? page, int? pageSize, CancellationToken token) =>
        {
            if (page is < 1 or > 10000 || pageSize is < 1 or > 100 || (browser && pageSize is > 1))
                return Results.BadRequest();

            var items = await inbox.ListAsync(includeRead ?? false, page ?? 1, pageSize ?? (browser ? 1 : 50), token);
            // A single bounded notification with UTF-8 JSON fits the interactive transport.
            return browser ? Results.Json(items, new JsonSerializerOptions(JsonSerializerDefaults.Web)
                { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) : Results.Ok(items);
        });
        group.MapGet("/unread", async (INotificationInbox<long> inbox, CancellationToken token)
            => Results.Ok(await inbox.GetUnreadCountAsync(token)));
        group.MapPost("/{id:guid}/read", async (Guid id, INotificationInbox<long> inbox, CancellationToken token)
            => await inbox.MarkReadAsync(id, token) ? Results.NoContent() : Results.NotFound());
        group.MapDelete("/{id:guid}", async (Guid id, INotificationInbox<long> inbox, CancellationToken token)
            => await inbox.DismissAsync(id, token) ? Results.NoContent() : Results.NotFound());
        group.MapGet("/preferences", async (string? category, INotificationPreferences<long> preferences, CancellationToken token) =>
        {
            if (category is not null && !NotificationValidation.IsCategory(category))
                return Results.BadRequest();
            return Results.Ok(await preferences.GetAsync(category, token));
        });
        group.MapPut("/preferences", async (string? category, NotificationPreference preference, INotificationPreferences<long> preferences,
            CatalogDbContext db, CancellationToken token) =>
        {
            if ((category is not null && !NotificationValidation.IsCategory(category)) || !NotificationValidation.IsPreference(preference))
                return Results.BadRequest();
            await preferences.SetAsync(preference, category, token);
            await db.SaveChangesAsync(token);
            return Results.NoContent();
        });
    }
}
