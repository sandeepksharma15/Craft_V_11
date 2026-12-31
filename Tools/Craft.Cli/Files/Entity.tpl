using System.ComponentModel.DataAnnotations;

namespace CraftModules.__Entity__;

public sealed class __Entity__
{
    public long Id { get; set; }

    public long Revision { get; set; }

    [Display(AutoGenerateField = true), Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Display(AutoGenerateField = true), Required, StringLength(60)]
    public string Category { get; set; } = "";

    [Display(AutoGenerateField = true), Range(typeof(decimal), "0", "1000000")]
    public decimal UnitPrice { get; set; }

    [Display(AutoGenerateField = true)]
    public bool Active { get; set; }
}
