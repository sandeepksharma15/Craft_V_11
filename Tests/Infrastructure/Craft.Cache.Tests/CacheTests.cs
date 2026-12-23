using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Craft.Core.Abstractions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Craft.Cache.Tests;

public sealed class CacheTests
{
    [Fact]
    public async Task MemoryCache_PreservesNullDefaultTypeAndSnapshotSemantics()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ServiceCollection services = new();
        services.AddCraftMemoryCache("memory-tests");
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        IGlobalCache cache = provider.GetRequiredService<IGlobalCache>();

        Assert.Null(provider.GetService<IDistributedCache>());
        Assert.False((await cache.GetAsync<int>("key", token)).Found);
        await cache.SetAsync("key", 0, cancellationToken: token);
        await cache.SetAsync<string?>("key", null, cancellationToken: token);
        Assert.Equal(new CacheLookup<int>(true, 0), await cache.GetAsync<int>("key", token));
        Assert.Equal(new CacheLookup<string?>(true, null), await cache.GetAsync<string?>("key", token));

        List<int> original = [1];
        await cache.SetAsync("key", original, cancellationToken: token);
        original.Add(2);
        List<int> loaded = (await cache.GetAsync<List<int>>("key", token)).Value!;
        Assert.Equal([1], loaded);
        loaded.Add(3);
        Assert.Equal([1], (await cache.GetAsync<List<int>>("key", token)).Value);

        int calls = 0;
        Task<string?> Factory(CancellationToken cancellationToken)
        {
            Assert.Equal(token, cancellationToken);
            calls++;
            return Task.FromResult<string?>(null);
        }

        Assert.Null(await cache.GetOrCreateAsync("new", Factory, cancellationToken: token));
        Assert.Null(await cache.GetOrCreateAsync("new", Factory, cancellationToken: token));
        Assert.Equal(1, calls);

        await cache.RemoveAsync<int>("key", token);
        Assert.False((await cache.GetAsync<int>("key", token)).Found);
        Assert.True((await cache.GetAsync<string?>("key", token)).Found);
        Assert.True((await cache.GetAsync<List<int>>("key", token)).Found);
    }

    [Fact]
    public async Task ScopeCaches_RequireTrustedContextAndIsolateTenantAndUser()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ServiceCollection services = new();
        services.AddCraftMemoryCache("scopes").AddCraftTenantCache<long>().AddCraftUserCache<long>()
            .AddCraftTenantUserCache<long, long>();
        RegisterIdentity<long, long>(services);
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope first = provider.CreateScope();
        using IServiceScope second = provider.CreateScope();
        using IServiceScope third = provider.CreateScope();

        Establish(first, 1L, 10L);
        Establish(second, 2L, 10L);
        Establish(third, 1L, 20L);

        IGlobalCache global = provider.GetRequiredService<IGlobalCache>();
        await global.SetAsync("same", "global", cancellationToken: token);
        ITenantCache tenant = first.ServiceProvider.GetRequiredService<ITenantCache>();
        ITenantCache otherTenant = second.ServiceProvider.GetRequiredService<ITenantCache>();
        ITenantCache sameTenant = third.ServiceProvider.GetRequiredService<ITenantCache>();
        await tenant.SetAsync("same", "tenant1", cancellationToken: token);
        await otherTenant.SetAsync("same", "tenant2", cancellationToken: token);
        Assert.Equal("tenant1", (await sameTenant.GetAsync<string>("same", token)).Value);
        Assert.Equal("tenant2", (await otherTenant.GetAsync<string>("same", token)).Value);

        IUserCache user = first.ServiceProvider.GetRequiredService<IUserCache>();
        IUserCache sameUser = second.ServiceProvider.GetRequiredService<IUserCache>();
        IUserCache otherUser = third.ServiceProvider.GetRequiredService<IUserCache>();
        await user.SetAsync("same", "user10", cancellationToken: token);
        Assert.Equal("user10", (await sameUser.GetAsync<string>("same", token)).Value);
        Assert.False((await otherUser.GetAsync<string>("same", token)).Found);

        ITenantUserCache combined = first.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache combinedSecond = second.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache combinedThird = third.ServiceProvider.GetRequiredService<ITenantUserCache>();
        await combined.SetAsync("same", "tenant1user10", cancellationToken: token);
        Assert.False((await combinedSecond.GetAsync<string>("same", token)).Found);
        Assert.False((await combinedThird.GetAsync<string>("same", token)).Found);
        await combinedSecond.SetAsync("same", "tenant2user10", cancellationToken: token);
        await combinedThird.SetAsync("same", "tenant1user20", cancellationToken: token);
        await combined.RemoveAsync<string>("same", token);
        Assert.False((await combined.GetAsync<string>("same", token)).Found);
        Assert.Equal("tenant2user10", (await combinedSecond.GetAsync<string>("same", token)).Value);
        Assert.Equal("tenant1user20", (await combinedThird.GetAsync<string>("same", token)).Value);
        Assert.Equal("tenant1", (await tenant.GetAsync<string>("same", token)).Value);
        Assert.Equal("user10", (await user.GetAsync<string>("same", token)).Value);
        Assert.Equal("global", (await global.GetAsync<string>("same", token)).Value);
    }

    [Fact]
    public async Task ScopeCaches_FailClosedBeforeBackendOrFactoryAndRejectChangedPartition()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend backend = new();
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(backend);
        services.AddCraftDistributedCache("fail").AddCraftTenantCache<long>().AddCraftUserCache<long>()
            .AddCraftTenantUserCache<long, long>();
        RegisterIdentity<long, long>(services);
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        ITenantCache tenant = scope.ServiceProvider.GetRequiredService<ITenantCache>();
        IUserCache user = scope.ServiceProvider.GetRequiredService<IUserCache>();
        ITenantUserCache combined = scope.ServiceProvider.GetRequiredService<ITenantUserCache>();
        TestTenant<long> currentTenant = scope.ServiceProvider.GetRequiredService<TestTenant<long>>();
        TestUser<long> currentUser = scope.ServiceProvider.GetRequiredService<TestUser<long>>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => tenant.GetAsync<string>("key", token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => user.SetAsync("key", "bad", cancellationToken: token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => combined.GetOrCreateAsync<string>("key",
            _ => throw new Exception("Factory must not run"), cancellationToken: token));
        Assert.Empty(backend.Values);

        currentTenant.IsAvailable = true;
        currentUser.IsAuthenticated = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => tenant.RemoveAsync<string>("key", token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => user.GetAsync<string>("key", token));
        currentTenant.HasId = true;
        currentUser.HasId = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => tenant.GetAsync<string>("key", token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => user.GetAsync<string>("key", token));

        Establish(scope, 1L, 10L);
        await Assert.ThrowsAsync<InvalidOperationException>(() => combined.GetOrCreateAsync<string>("key", _ =>
        {
            currentUser.Id = 20;
            return Task.FromResult("wrong partition");
        }, cancellationToken: token));
        Assert.Empty(backend.Values);

        currentUser.Id = 10;
        await combined.SetAsync("key", "private", cancellationToken: token);
        backend.AfterGet = () => currentUser.Id = 20;
        await Assert.ThrowsAsync<InvalidOperationException>(() => combined.GetAsync<string>("key", token));
        backend.AfterGet = null;
        Assert.False((await combined.GetAsync<string>("key", token)).Found);

        currentUser.Id = 10;
        backend.AfterSet = () => currentUser.Id = 20;
        await Assert.ThrowsAsync<InvalidOperationException>(() => combined.GetOrCreateAsync("other",
            _ => Task.FromResult("private"), cancellationToken: token));
        backend.AfterSet = null;
        Assert.False((await combined.GetAsync<string>("other", token)).Found);
        currentUser.Id = 10;
        Assert.Equal("private", (await combined.GetAsync<string>("other", token)).Value);
    }

    [Fact]
    public async Task KeyComposition_TypesNamespacesAndDelimitersCannotAlias()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend backend = new();
        using ServiceProvider firstProvider = CreateStringScopeProvider(backend, "app:one");
        using ServiceProvider secondProvider = CreateStringScopeProvider(backend, "app:two");
        using IServiceScope first = firstProvider.CreateScope();
        using IServiceScope second = firstProvider.CreateScope();
        using IServiceScope third = secondProvider.CreateScope();
        Establish(first, "tenant:1", "user");
        Establish(second, "tenant", "1:user");
        Establish(third, "tenant:1", "user");
        ITenantUserCache one = first.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache two = second.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache three = third.ServiceProvider.GetRequiredService<ITenantUserCache>();

        await one.SetAsync("secret-key", "first", cancellationToken: token);
        await two.SetAsync("secret-key", "second", cancellationToken: token);
        await three.SetAsync("secret-key", "third", cancellationToken: token);
        Assert.Equal("first", (await one.GetAsync<string>("secret-key", token)).Value);
        Assert.Equal("second", (await two.GetAsync<string>("secret-key", token)).Value);
        Assert.Equal("third", (await three.GetAsync<string>("secret-key", token)).Value);
        Assert.Equal(3, backend.Values.Count);
        Assert.All(backend.Values.Keys, key =>
        {
            Assert.StartsWith("craft:cache:v1:", key);
            Assert.DoesNotContain("secret-key", key);
            Assert.DoesNotContain("tenant", key);
        });

        first.ServiceProvider.GetRequiredService<TestTenant<string>>().Id = " ";
        await Assert.ThrowsAsync<ArgumentException>(() => one.GetAsync<string>("secret-key", token));
        first.ServiceProvider.GetRequiredService<TestTenant<string>>().Id = "\ud800";
        await Assert.ThrowsAsync<EncoderFallbackException>(() => one.GetAsync<string>("secret-key", token));
    }

    [Fact]
    public async Task KeyComposition_IntGuidAndDefaultKeyScopesAreAvailable()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend backend = new();
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(backend);
        services.AddCraftDistributedCache("types").AddCraftTenantCache<int>().AddCraftUserCache<Guid>()
            .AddCraftTenantUserCache<int, Guid>();
        RegisterIdentity<int, Guid>(services);
        using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
        using IServiceScope scope = provider.CreateScope();
        Establish(scope, -1, Guid.NewGuid());
        ITenantUserCache cache = scope.ServiceProvider.GetRequiredService<ITenantUserCache>();
        await cache.SetAsync("key", 3, cancellationToken: token);
        Assert.Equal(3, (await cache.GetAsync<int>("key", token)).Value);
        scope.ServiceProvider.GetRequiredService<TestUser<Guid>>().Id = Guid.Empty;
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync<int>("key", token));

        ServiceCollection defaults = new();
        defaults.AddCraftMemoryCache("default").AddCraftTenantCache().AddCraftUserCache().AddCraftTenantUserCache();
        RegisterIdentity<KeyType, KeyType>(defaults);
        using ServiceProvider defaultProvider = defaults.BuildServiceProvider(validateScopes: true);
        using IServiceScope defaultScope = defaultProvider.CreateScope();
        Assert.NotNull(defaultScope.ServiceProvider.GetRequiredService<ITenantCache>());
        Assert.NotNull(defaultScope.ServiceProvider.GetRequiredService<IUserCache>());
        Assert.NotNull(defaultScope.ServiceProvider.GetRequiredService<ITenantUserCache>());
    }

    [Fact]
    public async Task CacheOptions_ForwardAbsoluteExpirationAndEnforceBounds()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend backend = new();
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(backend);
        services.AddCraftDistributedCache("ttl", options =>
        {
            options.DefaultExpiration = TimeSpan.FromSeconds(27);
            options.MaximumEntryBytes = 16;
        });
        using ServiceProvider provider = services.BuildServiceProvider();
        IGlobalCache cache = provider.GetRequiredService<IGlobalCache>();

        await cache.SetAsync("key", 1, cancellationToken: token);
        Assert.Equal(TimeSpan.FromSeconds(27), backend.LastOptions?.AbsoluteExpirationRelativeToNow);
        Assert.Null(backend.LastOptions?.SlidingExpiration);
        await cache.GetOrCreateAsync("other", _ => Task.FromResult(4), TimeSpan.FromSeconds(5), token);
        Assert.Equal(TimeSpan.FromSeconds(5), backend.LastOptions?.AbsoluteExpirationRelativeToNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.SetAsync("big", new string('a', 17), cancellationToken: token));
        backend.Values[backend.LastKey!] = new byte[17];
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync<int>("other", token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cache.SetAsync("key", 1, TimeSpan.Zero, token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cache.GetOrCreateAsync("key", _ => Task.FromResult(1),
            TimeSpan.FromDays(31), token));
        await Assert.ThrowsAsync<ArgumentException>(() => cache.GetAsync<int>(" ", token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cache.GetAsync<int>(new string('a', 513), token));
        await Assert.ThrowsAsync<EncoderFallbackException>(() => cache.GetAsync<int>("\ud800", token));
        await Assert.ThrowsAsync<ArgumentNullException>(() => cache.GetOrCreateAsync<int>("key", null!, cancellationToken: token));
    }

    [Fact]
    public async Task BackendAndFactoryFailures_PropagateWithoutSilentFallback()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend backend = new();
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(backend);
        services.AddCraftDistributedCache("errors");
        using ServiceProvider provider = services.BuildServiceProvider();
        IGlobalCache cache = provider.GetRequiredService<IGlobalCache>();
        await cache.SetAsync("key", 42, cancellationToken: token);
        backend.Values[backend.LastKey!] = [0xff];
        await Assert.ThrowsAsync<JsonException>(() => cache.GetAsync<int>("key", token));

        InvalidOperationException failure = new("provider unavailable");
        backend.Failure = failure;
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync<int>("key", token)));
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => cache.SetAsync("key", 4, cancellationToken: token)));
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => cache.RemoveAsync<int>("key", token)));
        backend.Failure = null;

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cache.GetOrCreateAsync<int>("new", _ => Task.FromException<int>(failure), cancellationToken: token)));
        Assert.False((await cache.GetAsync<int>("new", token)).Found);

        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetAsync<int>("key", canceled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.SetAsync("key", 1, cancellationToken: canceled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.RemoveAsync<int>("key", canceled.Token));
        using CancellationTokenSource duringFactory = new();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetOrCreateAsync("new", _ =>
        {
            duringFactory.Cancel();
            return Task.FromResult(1);
        }, cancellationToken: duringFactory.Token));
        Assert.False((await cache.GetAsync<int>("new", token)).Found);
    }

    [Fact]
    public void Registration_RejectsDuplicatesAndInvalidNamespacesOrScopeTypes()
    {
        ServiceCollection services = new();
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftMemoryCache("app"));
        Assert.Throws<ArgumentException>(() => services.AddCraftMemoryCache(" "));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftMemoryCache(new string('a', 129)));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftMemoryCache("app", maximumMemoryBytes: 0));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftDistributedCache("app"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftTenantCache<long>());
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddCraftTenantCache<long>());

        services.AddCraftMemoryCache("app").AddCraftTenantCache<long>();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftMemoryCache("app"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftDistributedCache("app"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftTenantCache<int>());
        Assert.Throws<NotSupportedException>(() => services.AddCraftUserCache<decimal>());

        ServiceCollection multiple = new();
        multiple.AddSingleton<IDistributedCache>(new RecordingBackend());
        multiple.AddSingleton<IDistributedCache>(new RecordingBackend());
        Assert.Throws<InvalidOperationException>(() => multiple.AddCraftDistributedCache("app"));
    }

    [Theory]
    [InlineData(0, 100, 200)]
    [InlineData(2678400, 100, 200)]
    [InlineData(1, 0, 200)]
    [InlineData(1, 16777217, 20000000)]
    [InlineData(1, 201, 200)]
    public async Task Startup_RejectsInvalidOptions(int expirationSeconds, int entryBytes, long memoryBytes)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using IHost host = new HostBuilder().ConfigureServices(services =>
            services.AddCraftMemoryCache("options", options =>
            {
                options.DefaultExpiration = TimeSpan.FromSeconds(expirationSeconds);
                options.MaximumEntryBytes = entryBytes;
            }, memoryBytes)).Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(token));
    }

    [Fact]
    public async Task MemoryBackend_DoesNotReplaceHostDistributedProviderAndExpiresEntries()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecordingBackend hostBackend = new();
        ServiceCollection services = new();
        services.AddSingleton<IDistributedCache>(hostBackend);
        services.AddCraftMemoryCache("private", options => options.MaximumEntryBytes = 100, maximumMemoryBytes: 100);
        using ServiceProvider provider = services.BuildServiceProvider();
        IGlobalCache cache = provider.GetRequiredService<IGlobalCache>();
        Assert.Same(hostBackend, provider.GetRequiredService<IDistributedCache>());

        await cache.SetAsync("key", 5, TimeSpan.FromMilliseconds(20), token);
        Assert.Empty(hostBackend.Values);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while ((await cache.GetAsync<int>("key", timeout.Token)).Found)
            await Task.Delay(20, timeout.Token);

        Assert.False((await cache.GetAsync<int>("key", token)).Found);
    }

    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = ["memory"];
        if (Environment.GetEnvironmentVariable("CRAFT_REQUIRE_REDIS") == "1"
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_REDIS")))
            providers.Add("redis");

        return providers;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task SharedBackend_SeparateProvidersObserveScopedWritesAndInvalidation(string backend)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string name = "craft-cache-test:" + Guid.NewGuid().ToString("N");
        MemoryDistributedCache memory = new(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions()));
        ServiceCollection firstServices = new();
        ServiceCollection secondServices = new();
        foreach (ServiceCollection services in new[] { firstServices, secondServices })
        {
            if (backend == "redis")
            {
                string? connection = Environment.GetEnvironmentVariable("CRAFT_TEST_REDIS");
                Assert.False(string.IsNullOrWhiteSpace(connection));
                services.AddStackExchangeRedisCache(options =>
                {
                    options.Configuration = connection;
                    options.InstanceName = name + ":";
                });
            }
            else
                services.AddSingleton<IDistributedCache>(memory);

            services.AddCraftDistributedCache(name).AddCraftTenantCache<long>().AddCraftTenantUserCache<long, long>();
            RegisterIdentity<long, long>(services);
        }

        await using ServiceProvider firstProvider = firstServices.BuildServiceProvider(validateScopes: true);
        await using ServiceProvider secondProvider = secondServices.BuildServiceProvider(validateScopes: true);
        using IServiceScope first = firstProvider.CreateScope();
        using IServiceScope peer = secondProvider.CreateScope();
        using IServiceScope other = secondProvider.CreateScope();
        Establish(first, 1L, 11L);
        Establish(peer, 1L, 11L);
        Establish(other, 2L, 11L);

        ITenantUserCache writer = first.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache reader = peer.ServiceProvider.GetRequiredService<ITenantUserCache>();
        ITenantUserCache unrelated = other.ServiceProvider.GetRequiredService<ITenantUserCache>();
        await writer.SetAsync("invoice", "private", cancellationToken: token);
        Assert.Equal("private", (await reader.GetAsync<string>("invoice", token)).Value);
        Assert.False((await unrelated.GetAsync<string>("invoice", token)).Found);
        await unrelated.SetAsync("invoice", "other", cancellationToken: token);
        await reader.RemoveAsync<string>("invoice", token);
        Assert.False((await writer.GetAsync<string>("invoice", token)).Found);
        Assert.Equal("other", (await unrelated.GetAsync<string>("invoice", token)).Value);
        await unrelated.RemoveAsync<string>("invoice", token);

        await writer.SetAsync("temporary", "expires", TimeSpan.FromSeconds(2), token);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await reader.GetAsync<string>("temporary", timeout.Token)).Found)
            await Task.Delay(100, timeout.Token);

        Assert.False((await writer.GetAsync<string>("temporary", token)).Found);
    }

    private static ServiceProvider CreateStringScopeProvider(IDistributedCache backend, string applicationNamespace)
    {
        ServiceCollection services = new();
        services.AddSingleton(backend);
        services.AddCraftDistributedCache(applicationNamespace).AddCraftTenantUserCache<string, string>();
        RegisterIdentity<string, string>(services);

        return services.BuildServiceProvider(validateScopes: true);
    }

    private static void RegisterIdentity<TTenantKey, TUserKey>(IServiceCollection services)
        where TTenantKey : notnull where TUserKey : notnull
    {
        services.AddScoped<TestTenant<TTenantKey>>();
        services.AddScoped<ICurrentTenant<TTenantKey>>(provider => provider.GetRequiredService<TestTenant<TTenantKey>>());
        services.AddScoped<TestUser<TUserKey>>();
        services.AddScoped<ICurrentUser<TUserKey>>(provider => provider.GetRequiredService<TestUser<TUserKey>>());
    }

    private static void Establish<TTenantKey, TUserKey>(IServiceScope scope, TTenantKey tenantId, TUserKey userId)
        where TTenantKey : notnull where TUserKey : notnull
    {
        TestTenant<TTenantKey> tenant = scope.ServiceProvider.GetRequiredService<TestTenant<TTenantKey>>();
        tenant.Id = tenantId;
        tenant.HasId = true;
        tenant.IsAvailable = true;

        TestUser<TUserKey> user = scope.ServiceProvider.GetRequiredService<TestUser<TUserKey>>();
        user.Id = userId;
        user.HasId = true;
        user.IsAuthenticated = true;
    }

    private sealed class TestTenant<TKey> : ICurrentTenant<TKey> where TKey : notnull
    {
        public TKey Id { get; set; } = default!;
        public bool HasId { get; set; }
        public bool IsAvailable { get; set; }
        public string? Identifier => null;

        public bool TryGetId([MaybeNullWhen(false)] out TKey id)
        {
            id = Id;
            return HasId;
        }
    }

    private sealed class TestUser<TKey> : ICurrentUser<TKey> where TKey : notnull
    {
        public TKey Id { get; set; } = default!;
        public bool HasId { get; set; }
        public bool IsAuthenticated { get; set; }
        public string? Name => null;

        public bool TryGetId([MaybeNullWhen(false)] out TKey id)
        {
            id = Id;
            return HasId;
        }
    }

    private sealed class RecordingBackend : IDistributedCache
    {
        public Dictionary<string, byte[]> Values { get; } = [];
        public DistributedCacheEntryOptions? LastOptions { get; private set; }
        public string? LastKey { get; private set; }
        public Exception? Failure { get; set; }
        public Action? AfterGet { get; set; }
        public Action? AfterSet { get; set; }

        public byte[]? Get(string key)
        {
            CheckFailure();
            byte[]? value = Values.GetValueOrDefault(key);
            AfterGet?.Invoke();

            return value;
        }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Get(key));
        }

        public void Refresh(string key) => CheckFailure();

        public Task RefreshAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Refresh(key);
            return Task.CompletedTask;
        }

        public void Remove(string key)
        {
            CheckFailure();
            Values.Remove(key);
        }

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Remove(key);
            return Task.CompletedTask;
        }

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            CheckFailure();
            LastKey = key;
            LastOptions = options;
            Values[key] = value;
            AfterSet?.Invoke();
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Set(key, value, options);
            return Task.CompletedTask;
        }

        private void CheckFailure()
        {
            if (Failure is not null)
                throw Failure;
        }
    }
}
