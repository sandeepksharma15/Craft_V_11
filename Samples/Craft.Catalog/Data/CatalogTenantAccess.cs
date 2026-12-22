using System.Security.Claims;
using Craft.MultiTenant;

namespace Craft.Catalog.Data;

// Demo membership is intentionally separate from the tenant candidate claim.
internal sealed class CatalogTenantAccess : ITenantAccessPolicy<long>
{
    public ValueTask<bool> CanAccessAsync(ClaimsPrincipal user, TenantInfo<long> tenant, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool allowed = (user.Identity?.Name, tenant.Id) is ("catalog-demo", 1L) or ("catalog-demo-other", 2L);
        return ValueTask.FromResult(allowed);
    }
}
