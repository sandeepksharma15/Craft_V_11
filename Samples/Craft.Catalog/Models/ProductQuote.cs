namespace Craft.Catalog.Models;

public sealed record ProductQuote(int ProductId, int Quantity, long TotalInCents);
