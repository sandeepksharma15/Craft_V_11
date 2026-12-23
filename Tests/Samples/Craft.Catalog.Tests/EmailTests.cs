using Craft.Catalog.Data;
using Craft.Catalog.Emails;
using Craft.Catalog.Models;
using Craft.Emails;
using Craft.Jobs;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class EmailTests
{
    [Fact]
    public async Task Email_DeliversOnlyInTheEstablishedTenantAfterCommit()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        ProductDto product = (await catalog.Products.CreateAsync(new("Camera Pro", "Photography", 100), token)).Outcome.Value;
        CatalogEmailCapture capture = catalog.Services.GetRequiredService<CatalogEmailCapture>();
        IEmailTemplate<ProductDto> template = new ProductUpdatedTemplate();
        MailRequest message = template.CreateMessage(["demo@example.test"], product);
        Assert.Contains("Camera Pro", message.HtmlBody);
        Guid id;

        await using (AsyncServiceScope main = catalog.Services.CreateAsyncScope())
        {
            main.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
            id = main.ServiceProvider.GetRequiredService<IEmailQueue<CatalogDbContext>>().Queue(message).Value;
            Assert.Empty(capture.Accepted);
            await main.ServiceProvider.GetRequiredService<CatalogDbContext>().SaveChangesAsync(token);
        }

        await using (AsyncServiceScope other = catalog.Services.CreateAsyncScope())
        {
            other.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "other"));
            IOutboxDispatcher<CatalogDbContext> dispatcher = other.ServiceProvider.GetRequiredService<IOutboxDispatcher<CatalogDbContext>>();
            Assert.Equal(0, (await dispatcher.DispatchAsync(token)).Published);
        }

        Assert.Empty(capture.Accepted);
        IJobWorker<CatalogDbContext> worker = catalog.Services.GetRequiredService<IJobWorker<CatalogDbContext>>();
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(new CatalogEmailReceipt(id, 1), Assert.Single(capture.Accepted));
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
    }
}
