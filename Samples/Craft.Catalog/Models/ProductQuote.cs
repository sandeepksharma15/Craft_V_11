namespace Craft.Catalog.Models;

public sealed record ProductQuote(int ProductId, int Quantity, long TotalInCents)
{
    internal static string CacheKey(int id, int quantity, int priceInCents)
        => FormattableString.Invariant($"quote:v1:{id}:{quantity}:{priceInCents}");
}
