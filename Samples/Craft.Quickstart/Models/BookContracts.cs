using System.ComponentModel.DataAnnotations;

namespace Craft.Quickstart.Models;

public sealed record BookInput([Required, MaxLength(120)] string Title, bool IsRead = false);

public sealed record BookDto(long Id, string Title, bool IsRead, string? ETag);
