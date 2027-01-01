using System.ComponentModel.DataAnnotations;

namespace Domain.Purchasing;

public sealed class OrderLine
{
    public long Id { get; set; }
    public long Revision { get; set; }

    [Display(AutoGenerateField = true), Required, StringLength(120)]
    public string Item { get; set; } = "";

    [Display(AutoGenerateField = true), Range(1, 10000)]
    public int Quantity { get; set; }

    [Display(AutoGenerateField = true), Range(typeof(decimal), "0.01", "50000")]
    public decimal Price { get; set; }
}
