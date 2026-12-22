using System.Diagnostics.CodeAnalysis;
using Craft.Core.Abstractions;

namespace Craft.MultiTenant;

internal sealed class TenantContext<TKey> : ICurrentTenant<TKey>, ITenantContextInitializer<TKey> where TKey : notnull
{
    private TenantInfo<TKey>? _tenant;

    public string? Identifier => _tenant?.Identifier;
    public bool IsAvailable => _tenant is not null;

    public void Establish(TenantInfo<TKey> tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        if (!tenant.IsActive)
            throw new InvalidOperationException("Cannot establish an inactive tenant.");

        if (Interlocked.CompareExchange(ref _tenant, tenant, null) is not null)
            throw new InvalidOperationException("A tenant is already established. Create a new scope to change tenants.");
    }

    public bool TryGetId([MaybeNullWhen(false)] out TKey id)
    {
        TenantInfo<TKey>? tenant = _tenant;
        if (tenant is null)
        {
            id = default;
            return false;
        }

        id = tenant.Id;
        return true;
    }
}

internal sealed class DefaultCurrentTenant(ICurrentTenant<KeyType> tenant) : ICurrentTenant
{
    public string? Identifier => tenant.Identifier;
    public bool IsAvailable => tenant.IsAvailable;

    public bool TryGetId([MaybeNullWhen(false)] out KeyType id)
        => tenant.TryGetId(out id);
}
