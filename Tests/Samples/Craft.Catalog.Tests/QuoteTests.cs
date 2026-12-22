using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Craft.Catalog.Models;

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
