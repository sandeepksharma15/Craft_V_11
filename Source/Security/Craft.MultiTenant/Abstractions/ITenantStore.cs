namespace Craft.MultiTenant;

/// <summary>Look up a candidate in the authoritative, tenant-independent directory.</summary>
public interface ITenantStore<TKey> where TKey : notnull
{
    ValueTask<TenantInfo<TKey>?> FindAsync(string identifier, CancellationToken cancellationToken = default);
}
