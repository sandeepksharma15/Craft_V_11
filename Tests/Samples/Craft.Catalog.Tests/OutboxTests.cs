using System.Net;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.HttpServices.Models;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class OutboxTests
{
    [Fact]
    public async Task Catalog_PriceChangeCommitsWithAuditAndDeliversOnlyInOwningTenant()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        HttpResult<ProductDto> created = await catalog.Products.CreateAsync(new("Keyboard", "Music", 1000), token);
        int id = created.Outcome.Value.Id;
        HttpResult<ProductDto> changed = await catalog.Products.UpdateAsync(id, new("Keyboard", "Music", 1400),
            created.Response.ETag, token);
        Assert.True(changed.Outcome.IsSuccess);
        HttpResult<ProductDto> stale = await catalog.Products.UpdateAsync(id, new("Keyboard", "Music", 1500),
            created.Response.ETag, token);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Response.StatusCode);

        await using AsyncServiceScope other = catalog.Services.CreateAsyncScope();
        other.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "other"));
        IOutboxDispatcher<CatalogDbContext> otherDispatcher = other.ServiceProvider.GetRequiredService<IOutboxDispatcher<CatalogDbContext>>();
        Assert.Equal(0, (await otherDispatcher.DispatchAsync(token)).Published);

        await using AsyncServiceScope main = catalog.Services.CreateAsyncScope();
        main.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
        CatalogDbContext db = main.ServiceProvider.GetRequiredService<CatalogDbContext>();
        Assert.Equal(1400, (await db.Products.SingleAsync(token)).PriceInCents);
        Assert.Equal(2, await db.AuditTrails.CountAsync(token));

        IOutboxDispatcher<CatalogDbContext> dispatcher = main.ServiceProvider.GetRequiredService<IOutboxDispatcher<CatalogDbContext>>();
        Assert.Equal(new OutboxDispatchResult(1, 0, 0, 0), await dispatcher.DispatchAsync(token));
        Assert.Equal(0, (await dispatcher.DispatchAsync(token)).Published);
    }
}
