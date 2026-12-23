using System.Net.Http.Json;
using Craft.Cache;
using Craft.Catalog.Data;
using Craft.Catalog.Jobs;
using Craft.Catalog.Models;
using Craft.Jobs;
using Craft.MultiTenant;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class JobTests
{
    [Fact]
    public async Task QuoteInvalidationJob_RemovesOnlyTheEstablishedTenantsExactEntryAfterCommit()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        ProductDto product = (await catalog.Products.CreateAsync(new("Camera", "Photography", 100), token)).Outcome.Value;
        ProductQuote? quote = await catalog.Client.GetFromJsonAsync<ProductQuote>($"/api/v1/catalog/quotes/{product.Id}?quantity=2", token);
        Assert.NotNull(quote);
        string key = FormattableString.Invariant($"quote:v1:{product.Id}:2:100");

        await using AsyncServiceScope main = catalog.Services.CreateAsyncScope();
        main.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
        ITenantCache mainCache = main.ServiceProvider.GetRequiredService<ITenantCache>();
        await using AsyncServiceScope other = catalog.Services.CreateAsyncScope();
        other.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "other"));
        ITenantCache otherCache = other.ServiceProvider.GetRequiredService<ITenantCache>();
        await otherCache.SetAsync(key, quote, cancellationToken: token);

        main.ServiceProvider.GetRequiredService<IJobScheduler<CatalogDbContext>>()
            .Schedule<InvalidateQuoteJob, InvalidateQuoteArguments>(new(product.Id, 2, 100));
        await main.ServiceProvider.GetRequiredService<CatalogDbContext>().SaveChangesAsync(token);
        Assert.True((await mainCache.GetAsync<ProductQuote>(key, token)).Found);

        IJobWorker<CatalogDbContext> worker = catalog.Services.GetRequiredService<IJobWorker<CatalogDbContext>>();
        JobPollResult result = await worker.RunOnceAsync(token);
        Assert.Equal(2, result.ProcessedPartitions);
        Assert.Equal(1, result.Delivery.Published);
        Assert.False((await mainCache.GetAsync<ProductQuote>(key, token)).Found);
        Assert.Equal(quote, (await otherCache.GetAsync<ProductQuote>(key, token)).Value);
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
    }
}
