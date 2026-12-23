using System.ComponentModel.DataAnnotations;

namespace Craft.Catalog.Models;

public sealed record ProductDto(int Id, string Name, string Category, int PriceInCents, string? ETag);

public sealed record ProductInput(
    [Required, MaxLength(100)] string Name,
    [Required, MaxLength(60)] string Category,
    [Range(0, int.MaxValue)] int PriceInCents);
