using System.Net;
using System.Net.Http.Json;
using Craft.Catalog.Data;
using Craft.Catalog.Emails;
using Craft.Jobs;
using Craft.MultiTenant;
using Craft.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class NotificationTests
{
    private const string Route = "/api/v1/catalog/notifications";

    [Fact]
    public async Task Catalog_NotificationConsentDeliveryInboxAndTenantAuthorization()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        HttpClient client = catalog.Client;
        using HttpResponseMessage preference = await client.PutAsJsonAsync(Route + "/preferences",
            new NotificationPreference(NotificationChannel.InApp | NotificationChannel.Email), token);
        Assert.Equal(HttpStatusCode.NoContent, preference.StatusCode);
        Assert.Equal(new(NotificationChannel.InApp | NotificationChannel.Email),
            await client.GetFromJsonAsync<NotificationPreference>(Route + "/preferences", token));

        Guid id;
        await using (AsyncServiceScope producer = catalog.Services.CreateAsyncScope())
        {
            producer.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
            id = producer.ServiceProvider.GetRequiredService<INotificationQueue<CatalogDbContext, long>>()
                .Queue(new(1, "products", "Product ready", "Camera")
                {
                    Channels = NotificationChannel.InApp | NotificationChannel.Email
                }).Value;
            await producer.ServiceProvider.GetRequiredService<CatalogDbContext>().SaveChangesAsync(token);
        }

        Assert.Equal(0, await client.GetFromJsonAsync<long>(Route + "/unread", token));
        Assert.Equal(2, (await catalog.Services.GetRequiredService<IJobWorker<CatalogDbContext>>().RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(1, Assert.Single(catalog.Services.GetRequiredService<CatalogEmailCapture>().Accepted).TenantId);
        Assert.Equal(1, await client.GetFromJsonAsync<long>(Route + "/unread", token));
        Assert.Equal(id, Assert.Single((await client.GetFromJsonAsync<NotificationItem[]>(Route, token))!).Id);
        using HttpResponseMessage invalid = await client.GetAsync(Route + "?pageSize=101", token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        SetHeader(client, "Catalog-Tenant", "other");
        using HttpResponseMessage forbidden = await client.GetAsync(Route, token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        SetHeader(client, "Catalog-Demo", "2");
        Assert.Empty((await client.GetFromJsonAsync<NotificationItem[]>(Route, token))!);
        using HttpResponseMessage readOther = await client.PostAsync($"{Route}/{id}/read", null, token);
        Assert.Equal(HttpStatusCode.NotFound, readOther.StatusCode);
        using HttpResponseMessage dismissOther = await client.DeleteAsync($"{Route}/{id}", token);
        Assert.Equal(HttpStatusCode.NotFound, dismissOther.StatusCode);

        SetHeader(client, "Catalog-Demo", "1");
        SetHeader(client, "Catalog-Tenant", "main");
        using HttpResponseMessage read = await client.PostAsync($"{Route}/{id}/read", null, token);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        Assert.Equal(0, await client.GetFromJsonAsync<long>(Route + "/unread", token));
        Assert.Single((await client.GetFromJsonAsync<NotificationItem[]>(Route + "?includeRead=true", token))!);
        using HttpResponseMessage dismiss = await client.DeleteAsync($"{Route}/{id}", token);
        Assert.Equal(HttpStatusCode.NoContent, dismiss.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<NotificationItem[]>(Route + "?includeRead=true", token))!);

        client.DefaultRequestHeaders.Remove("Catalog-Demo");
        using HttpResponseMessage anonymous = await client.GetAsync(Route, token);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private static void SetHeader(HttpClient client, string key, string value)
    {
        client.DefaultRequestHeaders.Remove(key);
        client.DefaultRequestHeaders.Add(key, value);
    }
}
