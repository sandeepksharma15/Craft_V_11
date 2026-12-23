using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace Craft.Cache;

internal sealed class CacheStore(IDistributedCache backend, IOptions<CacheOptions> options, string applicationNamespace)
{
    #region Fields

    private readonly TimeSpan _defaultExpiration = options.Value.DefaultExpiration;
    private readonly int _maximumEntryBytes = options.Value.MaximumEntryBytes;

    #endregion

    #region Methods

    public string Key<T>(CachePartition partition, string key)
        => CacheKey.Create<T>(applicationNamespace, partition, key);

    public TimeSpan Expiration(TimeSpan? expiration)
    {
        TimeSpan lifetime = expiration ?? _defaultExpiration;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lifetime, TimeSpan.Zero, nameof(expiration));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lifetime, CacheOptions.MaximumExpiration, nameof(expiration));

        return lifetime;
    }

    public async Task<CacheLookup<T>> GetAsync<T>(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[]? bytes = await backend.GetAsync(key, cancellationToken);

        if (bytes is null)
            return default;

        ValidateSize(bytes);

        return new(true, JsonSerializer.Deserialize<T>(bytes));
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan expiration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        ValidateSize(bytes);

        DistributedCacheEntryOptions entry = new() { AbsoluteExpirationRelativeToNow = expiration };

        await backend.SetAsync(key, bytes, entry, cancellationToken);
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return backend.RemoveAsync(key, cancellationToken);
    }

    private void ValidateSize(byte[] bytes)
    {
        if (bytes.Length > _maximumEntryBytes)
            throw new InvalidOperationException("Cache entry exceeds the configured serialized size limit.");
    }

    #endregion
}
