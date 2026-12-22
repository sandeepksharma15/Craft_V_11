namespace Craft.MultiTenant;

/// <summary>Trusted host-only operation; establish an authorized tenant once in a new scope.</summary>
public interface ITenantContextInitializer<TKey> where TKey : notnull
{
    void Establish(TenantInfo<TKey> tenant);
}
