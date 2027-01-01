using System.ComponentModel.DataAnnotations;

namespace Domain.Purchasing;

public sealed class PurchaseOrder
{
    public long Id { get; set; }
    public long Revision { get; set; }

    [Display(AutoGenerateField = true), Required, StringLength(40)]
    public string Reference { get; set; } = "";

    [Display(AutoGenerateField = true), Required, StringLength(120)]
    public string Vendor { get; set; } = "";
}
