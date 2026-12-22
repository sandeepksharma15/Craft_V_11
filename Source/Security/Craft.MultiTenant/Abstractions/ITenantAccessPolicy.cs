using System.Security.Claims;

namespace Craft.MultiTenant;

/// <summary>Authorize the authenticated actor against the resolved tenant's current membership/policy.</summary>
public interface ITenantAccessPolicy<TKey> where TKey : notnull
{
    ValueTask<bool> CanAccessAsync(ClaimsPrincipal user, TenantInfo<TKey> tenant, CancellationToken cancellationToken = default);
}
