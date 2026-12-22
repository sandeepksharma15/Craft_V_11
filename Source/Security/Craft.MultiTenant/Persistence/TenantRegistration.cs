using Craft.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Data;

public static class TenantRegistration
{
    extension(CraftDataBuilder builder)
    {
        public CraftDataBuilder UseMultiTenancy()
            => builder.UseMultiTenancy<KeyType>();

        public CraftDataBuilder UseMultiTenancy<TKey>() where TKey : notnull
            => builder.AddFeature(services => new TenantFeature<TKey>(services.GetRequiredService<ICurrentTenant<TKey>>()));
    }
}
