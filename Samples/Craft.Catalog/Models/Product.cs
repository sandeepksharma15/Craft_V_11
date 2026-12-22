using Craft.Auditing.Attributes;
using Craft.Domain.Abstractions;

namespace Craft.Catalog.Models;

[Audit]
public sealed class Product : IEntity<int>, ISoftDelete, IHasConcurrency, IHasTenant<long>
{
    public int Id { get; set; }
    public long TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int PriceInCents { get; set; }
    public bool IsDeleted { get; set; }
    public string? ConcurrencyStamp { get; set; }
}
