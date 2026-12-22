namespace Craft.MultiTenant;

/// <summary>Immutable directory for static configuration, development and tests; not a mutable distributed store.</summary>
public sealed class InMemoryTenantStore<TKey> : ITenantStore<TKey> where TKey : notnull
{
    private readonly Dictionary<string, TenantInfo<TKey>> _tenants;

    public InMemoryTenantStore(IEnumerable<TenantInfo<TKey>> tenants)
    {
        ArgumentNullException.ThrowIfNull(tenants);

        _tenants = new(StringComparer.Ordinal);
        HashSet<TKey> ids = [];

        foreach (TenantInfo<TKey> tenant in tenants)
        {
            ArgumentNullException.ThrowIfNull(tenant);
            if (!_tenants.TryAdd(tenant.Identifier, tenant) || !ids.Add(tenant.Id))
                throw new ArgumentException("Tenant identifiers and keys must be unique.", nameof(tenants));
        }
    }

    public ValueTask<TenantInfo<TKey>?> FindAsync(string identifier, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        cancellationToken.ThrowIfCancellationRequested();

        return ValueTask.FromResult(_tenants.GetValueOrDefault(identifier));
    }
}
