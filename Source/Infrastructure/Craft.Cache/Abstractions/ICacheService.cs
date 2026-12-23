namespace Craft.Cache;

public interface ICacheService
{
    Task<CacheLookup<T>> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default);

    /// <summary>Cache-aside lookup. Concurrent misses may execute the factory more than once.</summary>
    Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null, CancellationToken cancellationToken = default);

    /// <summary>Remove the exact typed key in the current partition.</summary>
    Task RemoveAsync<T>(string key, CancellationToken cancellationToken = default);
}

public interface IGlobalCache : ICacheService;

public interface ITenantCache : ICacheService;

public interface IUserCache : ICacheService;

public interface ITenantUserCache : ICacheService;
