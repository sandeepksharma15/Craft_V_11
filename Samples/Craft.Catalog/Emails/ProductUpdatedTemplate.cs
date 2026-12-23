using System.Net;
using Craft.Catalog.Models;
using Craft.Emails;

namespace Craft.Catalog.Emails;

public sealed class ProductUpdatedTemplate : IEmailTemplate<ProductDto>
{
    public EmailContent Render(ProductDto product)
        => new("Catalog product updated",
            TextBody: FormattableString.Invariant($"{product.Name}: {product.PriceInCents / 100m:F2}"),
            HtmlBody: FormattableString.Invariant($"<p>{WebUtility.HtmlEncode(product.Name)}: {product.PriceInCents / 100m:F2}</p>"));
}
