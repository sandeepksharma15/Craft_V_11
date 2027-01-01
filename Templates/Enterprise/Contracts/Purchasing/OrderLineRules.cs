using System.ComponentModel.DataAnnotations;

namespace CraftModules.PurchaseOrder;

public sealed partial class OrderLineDraft : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (decimal.Round(Price, 2) != Price)
            yield return new ValidationResult("Use at most two decimal places.", [nameof(Price)]);

        if (Price * Quantity > 50000m)
            yield return new ValidationResult("Line total cannot exceed 50,000.", [nameof(Quantity)]);
    }
}
