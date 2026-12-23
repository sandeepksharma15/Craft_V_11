using Craft.Core.Abstractions;

namespace Craft.Cache;

internal abstract class CacheService(CacheStore store) : ICacheService
{
    public async Task<CacheLookup<T>> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        CachePartition partition = Partition();
        CacheLookup<T> result = await store.GetAsync<T>(store.Key<T>(partition, key), cancellationToken);
        EnsurePartition(partition);

        return result;
    }

    public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default)
        => store.SetAsync(store.Key<T>(Partition(), key), value, store.Expiration(expiration), cancellationToken);

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory,
        TimeSpan? expiration = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factory);

        CachePartition partition = Partition();
        string storageKey = store.Key<T>(partition, key);
        TimeSpan lifetime = store.Expiration(expiration);
        CacheLookup<T> cached = await store.GetAsync<T>(storageKey, cancellationToken);

        EnsurePartition(partition);
        if (cached.Found)
            return cached.Value!;

        cancellationToken.ThrowIfCancellationRequested();
        T value = await factory(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        EnsurePartition(partition);
        await store.SetAsync(storageKey, value, lifetime, cancellationToken);
        EnsurePartition(partition);

        return value;
    }

    public Task RemoveAsync<T>(string key, CancellationToken cancellationToken = default)
        => store.RemoveAsync(store.Key<T>(Partition(), key), cancellationToken);

    protected abstract CachePartition Partition();

    private void EnsurePartition(CachePartition partition)
    {
        if (Partition() != partition)
            throw new InvalidOperationException("The cache partition changed during the operation.");
    }
}

internal sealed class GlobalCache(CacheStore store) : CacheService(store), IGlobalCache
{
    protected override CachePartition Partition() => default;
}

internal sealed class TenantCache<TKey>(CacheStore store, ICurrentTenant<TKey> tenant)
    : CacheService(store), ITenantCache where TKey : notnull
{
    protected override CachePartition Partition() => new(CachePartition.TenantId(tenant), null);
}

internal sealed class UserCache<TKey>(CacheStore store, ICurrentUser<TKey> user)
    : CacheService(store), IUserCache where TKey : notnull
{
    protected override CachePartition Partition() => new(null, CachePartition.UserId(user));
}

internal sealed class TenantUserCache<TTenantKey, TUserKey>(CacheStore store, ICurrentTenant<TTenantKey> tenant, ICurrentUser<TUserKey> user)
    : CacheService(store), ITenantUserCache
    where TTenantKey : notnull
    where TUserKey : notnull
{
    protected override CachePartition Partition() => new(CachePartition.TenantId(tenant), CachePartition.UserId(user));
}
