using Craft.Jobs;

namespace Craft.Catalog.Jobs;

internal sealed class CatalogJobTenantSource : IJobTenantSource
{
    public Task<IReadOnlyList<string>> GetTenantIdentifiersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<string>>(["main", "other"]);
    }
}
