using Craft.AspNetCore.Results;
using Craft.Catalog.Models;
using Craft.Core.Results;
using Craft.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Craft.Catalog.Controllers;

internal static class QuoteEndpoints
{
    internal static void MapCatalogQuotes(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/catalog/quotes/{id:int}", QuoteAsync)
            .RequireAuthorization()
            .Produces<ProductQuote>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Microsoft.AspNetCore.Http.IResult> QuoteAsync(int id, int quantity,
        IReadRepository<Product, int> repository, CancellationToken cancellationToken)
    {
        if (quantity is < 1 or > 100)
            return Result<ProductQuote>.Failure(new Error("quote.quantity", "Quantity must be between 1 and 100.",
                ErrorKind.Validation, "quantity")).ToHttpResult();

        Product? product = await repository.GetAsync(id, cancellationToken: cancellationToken);
        if (product is null)
            return Result<ProductQuote>.Failure(new Error("quote.product_missing", "Product not found.", ErrorKind.NotFound))
                .ToHttpResult();

        ProductQuote quote = new(id, quantity, (long)product.PriceInCents * quantity);

        return Result<ProductQuote>.Success(quote).ToHttpResult();
    }
}
