using System.ComponentModel.DataAnnotations;
using Craft.Domain.Base;

namespace Craft.Quickstart.Models;

public sealed class Book : BaseEntity
{
    [MaxLength(120)]
    public string Title { get; set; } = string.Empty;

    public bool IsRead { get; set; }
}
