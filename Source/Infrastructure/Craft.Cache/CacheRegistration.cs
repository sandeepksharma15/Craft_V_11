using Craft.Cache;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public static class CacheRegistration
{
    private static readonly object _memoryBackend = new();

    extension(IServiceCollection services)
    {
        /// <summary>Register one private, size-limited in-process cache without replacing the host's IDistributedCache.</summary>
        public IServiceCollection AddCraftMemoryCache(string applicationNamespace, Action<CacheOptions>? configure = null,
            long maximumMemoryBytes = 64 * 1024 * 1024)
        {
            ValidateRegistration(services, applicationNamespace);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maximumMemoryBytes, 0);

            services.AddKeyedSingleton<IDistributedCache>(_memoryBackend, (_, _) =>
                new MemoryDistributedCache(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions { SizeLimit = maximumMemoryBytes })));
            AddOptions(services, configure, maximumMemoryBytes);
            services.AddSingleton(provider => new CacheStore(provider.GetRequiredKeyedService<IDistributedCache>(_memoryBackend),
                provider.GetRequiredService<IOptions<CacheOptions>>(), applicationNamespace));
            services.AddSingleton<IGlobalCache, GlobalCache>();

            return services;
        }

        /// <summary>Use the host's already registered native distributed-cache provider; never fall back to memory.</summary>
        public IServiceCollection AddCraftDistributedCache(string applicationNamespace, Action<CacheOptions>? configure = null)
        {
            ValidateRegistration(services, applicationNamespace);
            if (services.Count(descriptor => descriptor.ServiceType == typeof(IDistributedCache) && !descriptor.IsKeyedService) != 1)
                throw new InvalidOperationException("Register exactly one native IDistributedCache provider before Craft distributed caching.");

            AddOptions(services, configure, long.MaxValue);
            services.AddSingleton(provider => new CacheStore(provider.GetRequiredService<IDistributedCache>(),
                provider.GetRequiredService<IOptions<CacheOptions>>(), applicationNamespace));
            services.AddSingleton<IGlobalCache, GlobalCache>();

            return services;
        }

        public IServiceCollection AddCraftTenantCache<TKey>() where TKey : notnull
        {
            CachePartition.EnsureSupported<TKey>();
            return AddScope<ITenantCache, TenantCache<TKey>>(services);
        }

        public IServiceCollection AddCraftTenantCache()
            => services.AddCraftTenantCache<KeyType>();

        public IServiceCollection AddCraftUserCache<TKey>() where TKey : notnull
        {
            CachePartition.EnsureSupported<TKey>();
            return AddScope<IUserCache, UserCache<TKey>>(services);
        }

        public IServiceCollection AddCraftUserCache()
            => services.AddCraftUserCache<KeyType>();

        public IServiceCollection AddCraftTenantUserCache<TTenantKey, TUserKey>()
            where TTenantKey : notnull where TUserKey : notnull
        {
            CachePartition.EnsureSupported<TTenantKey>();
            CachePartition.EnsureSupported<TUserKey>();

            return AddScope<ITenantUserCache, TenantUserCache<TTenantKey, TUserKey>>(services);
        }

        public IServiceCollection AddCraftTenantUserCache()
            => services.AddCraftTenantUserCache<KeyType, KeyType>();
    }

    private static void ValidateRegistration(IServiceCollection services, string applicationNamespace)
    {
        ArgumentNullException.ThrowIfNull(services);
        CacheKey.ValidateText(applicationNamespace, 128, nameof(applicationNamespace));

        if (services.Any(descriptor => descriptor.ServiceType == typeof(CacheStore) || descriptor.ServiceType == typeof(IGlobalCache)))
            throw new InvalidOperationException("Register Craft caching once with a single backend.");
    }

    private static void AddOptions(IServiceCollection services, Action<CacheOptions>? configure, long maximumMemoryBytes)
        => services.AddOptions<CacheOptions>()
            .Configure(configure ?? (_ => { }))
            .Validate(options => CacheOptions.IsValid(options) && options.MaximumEntryBytes <= maximumMemoryBytes,
                "Invalid Craft cache expiration or entry size configuration.")
            .ValidateOnStart();

    private static IServiceCollection AddScope<TService, TImplementation>(IServiceCollection services)
        where TService : class where TImplementation : class, TService
    {
        ArgumentNullException.ThrowIfNull(services);

        if (!services.Any(descriptor => descriptor.ServiceType == typeof(CacheStore)))
            throw new InvalidOperationException("Register a Craft cache backend before registering a cache scope.");

        if (services.Any(descriptor => descriptor.ServiceType == typeof(TService)))
            throw new InvalidOperationException("Each Craft cache scope may be registered only once.");

        return services.AddScoped<TService, TImplementation>();
    }
}
