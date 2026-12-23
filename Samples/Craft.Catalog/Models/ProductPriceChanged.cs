using Craft.Domain.Events;

namespace Craft.Catalog.Models;

public sealed class ProductPriceChanged(int productId, int previousPriceInCents, int priceInCents) : DomainEventBase
{
    public override string EventType => "catalog.product.price-changed.v1";
    public int ProductId { get; } = productId;
    public int PreviousPriceInCents { get; } = previousPriceInCents;
    public int PriceInCents { get; } = priceInCents;
}
