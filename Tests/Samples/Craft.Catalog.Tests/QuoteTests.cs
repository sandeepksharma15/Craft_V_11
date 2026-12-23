using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Craft.Catalog.Models;
using Craft.Cache;
using Craft.HttpServices.Models;
using Craft.MultiTenant;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class QuoteTests
{
    [Fact]
    public async Task Quote_UsesResultTranslationAndExistingRepository()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        ProductDto product = (await catalog.Products.CreateAsync(new("Camera", "Photography", 12000), token)).Outcome.Value;
        string path = $"/api/v1/catalog/quotes/{product.Id}";

        ProductQuote? quote = await catalog.Client.GetFromJsonAsync<ProductQuote>($"{path}?quantity=2", token);
        Assert.Equal(new ProductQuote(product.Id, 2, 24000), quote);

        using HttpResponseMessage invalid = await catalog.Client.GetAsync($"{path}?quantity=0", token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using JsonDocument problem = JsonDocument.Parse(await invalid.Content.ReadAsStringAsync(token));
        Assert.Equal("quote.quantity", problem.RootElement.GetProperty("errorCodes")[0].GetString());
        Assert.Equal("Quantity must be between 1 and 100.",
            problem.RootElement.GetProperty("errors").GetProperty("quantity")[0].GetString());

        using HttpResponseMessage missing = await catalog.Client.GetAsync("/api/v1/catalog/quotes/-1?quantity=1", token);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task QuoteCache_UsesTrustedTenantAndCurrentAuthorizedProductPrice()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        HttpResult<ProductDto> created = await catalog.Products.CreateAsync(new("Camera", "Photography", 100), token);
        int id = created.Outcome.Value.Id;
        string path = $"/api/v1/catalog/quotes/{id}?quantity=2";
        Assert.Equal(new ProductQuote(id, 2, 200), await catalog.Client.GetFromJsonAsync<ProductQuote>(path, token));

        using IServiceScope main = catalog.Services.CreateScope();
        main.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
        using IServiceScope other = catalog.Services.CreateScope();
        other.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(2, "other"));
        string key = FormattableString.Invariant($"quote:v1:{id}:2:100");

        Assert.Equal(new ProductQuote(id, 2, 200), (await main.ServiceProvider.GetRequiredService<ITenantCache>()
            .GetAsync<ProductQuote>(key, token)).Value);
        Assert.False((await other.ServiceProvider.GetRequiredService<ITenantCache>()
            .GetAsync<ProductQuote>(key, token)).Found);

        HttpResult<ProductDto> updated = await catalog.Products.UpdateAsync(id, new("Camera", "Photography", 150),
            created.Response.ETag, token);
        Assert.True(updated.Outcome.IsSuccess);
        Assert.Equal(new ProductQuote(id, 2, 300), await catalog.Client.GetFromJsonAsync<ProductQuote>(path, token));

        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Demo");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Demo", "2");
        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Tenant", "other");
        using HttpResponseMessage forbiddenProduct = await catalog.Client.GetAsync(path, token);
        Assert.Equal(HttpStatusCode.NotFound, forbiddenProduct.StatusCode);

        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Demo");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Demo", "1");
        catalog.Client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Tenant", "main");
        Assert.True((await catalog.Products.DeleteAsync(id, updated.Response.ETag, token)).Outcome.IsSuccess);
        using HttpResponseMessage deleted = await catalog.Client.GetAsync(path, token);
        Assert.Equal(HttpStatusCode.NotFound, deleted.StatusCode);
    }

    [Fact]
    public async Task OpenApi_DescribesActualControllerAndMinimalApiDtos()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        using HttpResponseMessage response = await catalog.Client.GetAsync("/openapi/v1.json", token);
        response.EnsureSuccessStatusCode();
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        JsonElement paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/catalog/quotes/{id}", out JsonElement route));
        JsonElement responses = route.GetProperty("get").GetProperty("responses");
        Assert.True(responses.TryGetProperty("200", out _));
        Assert.True(responses.TryGetProperty("400", out _));
        Assert.True(responses.TryGetProperty("404", out _));
        Assert.Contains(paths.EnumerateObject(), path => path.Name.Contains("/api/Products", StringComparison.OrdinalIgnoreCase));

        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Contains(schemas.EnumerateObject(), schema => schema.Name.Contains(nameof(ProductQuote), StringComparison.Ordinal));
        Assert.Contains(schemas.EnumerateObject(), schema => schema.Name.Contains(nameof(ProductDto), StringComparison.Ordinal));
        Assert.Contains(schemas.EnumerateObject(), schema => schema.Name.Contains(nameof(ProductInput), StringComparison.Ordinal));
    }

    [Fact]
    public async Task QuoteAndOpenApi_RequireAuthentication()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: token);

        using HttpResponseMessage quote = await catalog.Client.GetAsync("/api/v1/catalog/quotes/1?quantity=1", token);
        Assert.Equal(HttpStatusCode.Unauthorized, quote.StatusCode);
        using HttpResponseMessage openApi = await catalog.Client.GetAsync("/openapi/v1.json", token);
        Assert.Equal(HttpStatusCode.Unauthorized, openApi.StatusCode);
    }
}
