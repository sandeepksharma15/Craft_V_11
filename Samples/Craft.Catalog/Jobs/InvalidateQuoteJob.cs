using Craft.Cache;
using Craft.Catalog.Models;
using Craft.Jobs;

namespace Craft.Catalog.Jobs;

public sealed record InvalidateQuoteArguments(int ProductId, int Quantity, int PriceInCents);

public sealed class InvalidateQuoteJob(ITenantCache cache) : IBackgroundJob<InvalidateQuoteArguments>
{
    public Task ExecuteAsync(InvalidateQuoteArguments arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (arguments.ProductId <= 0 || arguments.Quantity is < 1 or > 100 || arguments.PriceInCents < 0)
            throw new ArgumentOutOfRangeException(nameof(arguments));

        return cache.RemoveAsync<ProductQuote>(ProductQuote.CacheKey(arguments.ProductId, arguments.Quantity,
            arguments.PriceInCents), cancellationToken);
    }
}
