# Craft.Cache (P2.2)

Optional, provider-neutral application caching. It uses the native .NET IDistributedCache
contract for both a private memory backend and an application-selected distributed backend.
There is no Redis, EF, ASP.NET, Craft.Authentication, Craft.Configuration or repository dependency in
this package. The only Craft dependency is the read-only identity/tenant contracts in Core.

## Consumer setup

Choose one backend per application. For an in-process cache:

```csharp
builder.Services.AddCraftMemoryCache("my-app-production");
```

For an actual distributed backend, reference its native provider in the application. For
example, with Microsoft.Extensions.Caching.StackExchangeRedis:

```csharp
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName = "my-app-production:";
});
builder.Services.AddCraftDistributedCache("my-app-production");
```

The host must register exactly one unkeyed IDistributedCache before selecting the distributed
backend. The native Redis package is used by the integration tests, not referenced by
Craft.Cache. There is no implicit memory fallback, provider discovery or second local cache.
Use a unique, stable application/environment namespace for each security boundary on a
shared cache. A namespace is **not** a credential or an authorization boundary against an
untrusted host with direct backend access.

The private memory registration does not replace or reconfigure the host's IDistributedCache.
It stores serialized payloads with an approximate 64 MiB payload-size limit by default;
maximumMemoryBytes changes that budget. This is not a hard process-memory limit. Capacity
eviction, loss on process restart and failure to retain an entry are normal cache behavior.

## Explicit scope

Select the interface according to the data being cached:

| Interface | Partition | Registration |
| --- | --- | --- |
| IGlobalCache | Shared by the whole application namespace | Added with the selected backend |
| ITenantCache | Established tenant ID | AddCraftTenantCache<TKey>() |
| IUserCache | Authenticated global account ID | AddCraftUserCache<TKey>() |
| ITenantUserCache | Established tenant ID and authenticated account ID | AddCraftTenantUserCache<TTenantKey, TUserKey>() |

The named interfaces share ICacheService's async operations. No unqualified ICacheService is
registered; choose an interface explicitly. The scoped integrations consume the existing
ICurrentTenant<TKey> and ICurrentUser<TKey> contracts, supplied by the application's trusted
tenant/authentication infrastructure. With the normal default key configuration:

```csharp
builder.Services.AddCraftMemoryCache("my-app-production")
    .AddCraftTenantCache()
    .AddCraftTenantUserCache();
```

Do not use IUserCache for data that varies by tenant. Tenant-only values must be safe for
every authorized user in that tenant; use ITenantUserCache for user-specific values.
A tenant or user ID is never taken from a cache key, request header, DTO or caller-supplied
scope. A missing or invalid current identity fails closed before cache access. Use normal
short-lived trusted request/job scopes; do not share scoped caches across users or manually
change identity during an operation. Cache reads and cache-aside fills detect a changed
partition before returning or storing the result; authorization is still the host's responsibility.

Numeric int/long, Guid and bounded ordinal string identifiers are supported. Zero, empty Guid,
blank strings and malformed Unicode are rejected. The host must use canonical stable IDs
consistent with its account/tenant stores and database collation. Unsupported ID types
require an explicit new encoding contract, not arbitrary ToString conversions.

## Usage

Inject the appropriate interface. Use an application-owned logical key (up to 512 characters)
and a concrete serializable DTO.

```csharp
ProductSummary summary = await tenantCache.GetOrCreateAsync(
    $"products:v1:{productId}",
    cancellationToken => LoadAuthorizedSummaryAsync(productId, cancellationToken),
    cancellationToken: cancellationToken);

CacheLookup<ProductSummary> entry = await tenantCache.GetAsync<ProductSummary>(
    $"products:v1:{productId}", cancellationToken);

await tenantCache.SetAsync($"products:v1:{productId}", summary,
    TimeSpan.FromMinutes(2), cancellationToken);

await tenantCache.RemoveAsync<ProductSummary>($"products:v1:{productId}", cancellationToken);
```

Found distinguishes a missing value from an intentionally cached null or default (including
zero). Values are JSON snapshots with native System.Text.Json semantics, not shared mutable
object instances or tracked EF entities. Cache keys use a versioned SHA-256 digest of the
application namespace, tenant/user identity partition, exact value type and logical key.
Type and scope changes produce different entries. The digest avoids exposing raw values or
logical keys in ordinary backend key listings; it is not encryption. Use explicit schema
version prefixes when DTOs change and do not cache credentials, session tokens or protected
authorization decisions. Avoid unbounded external input as a cache key.

The default absolute lifetime is five minutes; set CacheOptions.DefaultExpiration when
registering the backend or provide a positive per-entry expiration (at most 30 days).
MaximumEntryBytes defaults to 1 MiB (maximum 16 MiB); oversize serialized values are rejected
rather than silently stored/truncated. This limits stored payloads, not allocations during
serialization. Options are validated at host startup and snapshotted for the singleton store.
No sliding or immortal entries. Native provider failures, malformed data, factory failures
and cancellation propagate; the application chooses whether a noncritical cache read can
fall back to its source of truth.

## Invalidation and consistency

RemoveAsync<T> removes one exact typed key in the selected partition; with a real shared
distributed backend, other consumers of that same key see the removal without a hidden L1.
There is no wildcard erase, flush, key scanner, automatic entity interception or automatic
repository/query/HTTP response caching. Invalidate known keys only **after** a successful
business transaction; for dependent query sets, design versioned keys or explicit
application-owned invalidation events. A stale concurrent cache-aside fill can race a removal,
and concurrent misses may execute the factory multiple times. This is ordinary cache-aside,
not distributed locking, exactly-once loading, or linearizable cache/database consistency.
If stronger coordination is required, consider native HybridCache or an explicit domain
versioning/outbox protocol, taking care of multi-instance invalidation semantics.

The reference Catalog quote endpoint first loads the authorized current product from the
tenant-safe repository. It then caches the derived quote by product ID, quantity and price
inside the trusted tenant partition. A changed price uses a different key and a deleted or
inaccessible product remains unavailable. This demonstrates safe versioned derived values,
not a performance claim for trivial arithmetic.

## V10 migration

- Memory and Redis: use native providers, selected explicitly; no provider factory or Redis
  dependency in the base library.
- CacheService/GetOrSet: use async GetOrCreateAsync and exact typed Get/Set/Remove.
- CacheResult: use CacheLookup for hit/miss; unexpected infrastructure errors propagate.
- CacheKeyGenerator: versioned typed partition keys replace truncated MD5 and simple type names.
- Pattern/entity invalidators, statistics/attributes, hybrid and null providers: no parallel
  framework, undiscriminated key scanning or silent disablement. Use provider-native telemetry,
  explicit invalidation and native capabilities where an actual host requires them.

Real Redis is exercised in the optional CI provider job using isolated namespaces and no
bulk deletion. Production provider TLS/credentials, capacity monitoring, abuse limits, durable
invalidation and data retention remain deployment-specific. Native AOT DTO serialization
requires validation in a consuming application.
