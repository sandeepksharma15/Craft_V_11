using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Craft.Catalog;
using Craft.Catalog.Client;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Core.Pagination;
using Craft.HttpServices.Models;
using Craft.MultiTenant;
using Craft.Jobs;
using Craft.Catalog.Jobs;
using Craft.Catalog.Emails;
using Craft.Emails;
using Craft.Core.Results;
using Craft.Notifications;
using System.Net.Http.Json;
using Craft.QuerySpec;
using Microsoft.Extensions.DependencyInjection;

if (args.SequenceEqual(["--verify-interactive-browser"]))
{
    string password = Environment.GetEnvironmentVariable("CRAFT_CATALOG_BROWSER_TEST_PASSWORD")
        ?? throw new InvalidOperationException("A randomly generated browser verification password is required.");
    using RSA key = RSA.Create(2048);
    CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    SubjectAlternativeNameBuilder names = new();
    names.AddDnsName("localhost");
    names.AddIpAddress(IPAddress.Loopback);
    request.CertificateExtensions.Add(names.Build());
    using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1));
    await using CatalogSession verification = await CatalogSession.StartBrowserVerificationAsync(password, certificate);
    Console.WriteLine($"CATALOG_BROWSER_ORIGIN={verification.Client.BaseAddress}");
    await verification.WaitForShutdownAsync();
    return;
}

await using CatalogSession catalog = await CatalogSession.StartAsync();
IProductsService products = catalog.Products;

HttpResult<ProductDto> keyboard = await products.CreateAsync(new("Studio Keyboard", "Music", 19900));
_ = (await products.CreateAsync(new("Camera Bag", "Photography", 4500))).Outcome.Value;
_ = (await products.CreateAsync(new("Midi Controller", "Music", 12900))).Outcome.Value;

QueryRequest query = new QueryBuilder<ProductDto>()
    .Where(product => product.Category, "Music")
    .Search(product => product.Name, "%Controller%")
    .Search(product => product.Name, "%Keyboard%")
    .OrderBy(product => product.PriceInCents)
    .SetPage(1, 10)
    .Build();

Page<ProductDto> page = (await products.SearchAsync(query)).Outcome.Value;
Console.WriteLine($"Matching products: {page.Pagination.TotalCount}");
foreach (ProductDto product in page.Items)
    Console.WriteLine($"{product.Name} ({product.Category}) — {product.PriceInCents / 100m:F2}");

ProductDto created = keyboard.Outcome.Value;
HttpResult deletion = await products.DeleteAsync(created.Id, keyboard.Response.ETag);
if (deletion.Outcome.IsFailure)
    throw new InvalidOperationException("Delete failed.");

HttpResult<ProductDto> restored = await products.RestoreAsync(created.Id, deletion.Response.ETag);
Console.WriteLine($"Restored: {restored.Outcome.Value.Name}");

HttpResult<ProductDto> changed = await products.UpdateAsync(created.Id, new("Studio Keyboard", "Music", 18500), restored.Response.ETag);
if (changed.Outcome.IsFailure)
    throw new InvalidOperationException("Price update failed.");

using HttpResponseMessage consent = await catalog.Client.PutAsJsonAsync("/api/v1/catalog/notifications/preferences",
    new NotificationPreference(NotificationChannel.InApp | NotificationChannel.Email));
consent.EnsureSuccessStatusCode();

await using (AsyncServiceScope producer = catalog.Services.CreateAsyncScope())
{
    producer.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
    producer.ServiceProvider.GetRequiredService<IJobScheduler<CatalogDbContext>>()
        .Schedule<InvalidateQuoteJob, InvalidateQuoteArguments>(new(created.Id, 1, restored.Outcome.Value.PriceInCents));
    IEmailTemplate<ProductDto> template = new ProductUpdatedTemplate();
    MailRequest message = template.CreateMessage(["demo@example.test"], changed.Outcome.Value);
    Result<Guid> queued = producer.ServiceProvider.GetRequiredService<IEmailQueue<CatalogDbContext>>().Queue(message);
    if (queued.IsFailure)
        throw new InvalidOperationException("Demo email staging failed.");

    Result<Guid> notice = producer.ServiceProvider.GetRequiredService<INotificationQueue<CatalogDbContext, long>>()
        .Queue(new(1, "catalog.product", "Product updated", changed.Outcome.Value.Name)
        {
            Channels = NotificationChannel.InApp | NotificationChannel.Email
        });
    if (notice.IsFailure)
        throw new InvalidOperationException("Demo notification staging failed.");

    await producer.ServiceProvider.GetRequiredService<CatalogDbContext>().SaveChangesAsync();
}

JobPollResult delivery = await catalog.Services.GetRequiredService<IJobWorker<CatalogDbContext>>().RunOnceAsync();
Console.WriteLine($"Committed events and jobs delivered: {delivery.Delivery.Published}");

Console.WriteLine($"Unread notifications: {await catalog.Client.GetFromJsonAsync<long>("/api/v1/catalog/notifications/unread")}");
Console.WriteLine($"Demo email acceptances (no external mail): {catalog.Services.GetRequiredService<CatalogEmailCapture>().Accepted.Count}");
