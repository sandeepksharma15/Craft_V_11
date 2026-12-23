using Craft.Catalog;
using Craft.Catalog.Client;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Core.Pagination;
using Craft.HttpServices.Models;
using Craft.MultiTenant;
using Craft.Outbox;
using Craft.QuerySpec;
using Microsoft.Extensions.DependencyInjection;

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

await using AsyncServiceScope worker = catalog.Services.CreateAsyncScope();
worker.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
IOutboxDispatcher<CatalogDbContext> dispatcher = worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<CatalogDbContext>>();
OutboxDispatchResult delivery = await dispatcher.DispatchAsync();
Console.WriteLine($"Committed price-change messages delivered: {delivery.Published}");
