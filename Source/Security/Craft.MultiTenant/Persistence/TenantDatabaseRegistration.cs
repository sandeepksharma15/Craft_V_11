using Craft.Core.Abstractions;
using Craft.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.MultiTenant;

public static class TenantDatabaseRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftTenantDbContext<TContext>(
            Action<IServiceProvider, KeyType, DbContextOptionsBuilder> configureProvider,
            Action<CraftDataBuilder> configureFeatures)
            where TContext : DbContext, ICraftDbContext
            => services.AddCraftTenantDbContext<TContext, KeyType>(configureProvider, configureFeatures);

        /// <summary>Choose a database from an established tenant key. No implicit shared or default database.</summary>
        public IServiceCollection AddCraftTenantDbContext<TContext, TKey>(
            Action<IServiceProvider, TKey, DbContextOptionsBuilder> configureProvider,
            Action<CraftDataBuilder> configureFeatures)
            where TContext : DbContext, ICraftDbContext
            where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configureProvider);
            ArgumentNullException.ThrowIfNull(configureFeatures);

            return services.AddCraftDbContext<TContext>((provider, options) =>
            {
                ICurrentTenant<TKey> tenant = provider.GetRequiredService<ICurrentTenant<TKey>>();
                if (!tenant.IsAvailable || !tenant.TryGetId(out TKey? id) || EqualityComparer<TKey>.Default.Equals(id, default)
                    || id is string text && string.IsNullOrWhiteSpace(text))
                    throw new InvalidOperationException("An established tenant is required before selecting its database.");

                configureProvider(provider, id, options);
            }, features =>
            {
                features.UseMultiTenancy<TKey>();
                configureFeatures(features);
            });
        }
    }
}
