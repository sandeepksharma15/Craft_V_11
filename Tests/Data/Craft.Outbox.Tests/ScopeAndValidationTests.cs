using System.Globalization;
using System.Text;
using System.Transactions;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.MultiTenant;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Outbox.Tests;

public sealed class ScopeAndValidationTests
{
    [Fact]
    public async Task TenantOutbox_IsolatesMessagesAndMaintenanceAcrossCachedModels()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new(options: new() { MaximumAttempts = 1 });
        await fixture.InitializeAsync<TenantOrdersContext>(token);
        OrderPlaced first = new("first tenant");
        OrderPlaced second = new("second tenant");

        await using (AsyncServiceScope scope = fixture.CreateScope(1))
        {
            TenantOrdersContext db = scope.ServiceProvider.GetRequiredService<TenantOrdersContext>();
            db.Orders.Add(new TenantOrder());
            db.EnqueueOutbox(first);
            await db.SaveChangesAsync(token);
        }

        await using (AsyncServiceScope scope = fixture.CreateScope(2))
        {
            TenantOrdersContext db = scope.ServiceProvider.GetRequiredService<TenantOrdersContext>();
            db.Orders.Add(new TenantOrder());
            db.EnqueueOutbox(second);
            await db.SaveChangesAsync(token);
        }

        await using AsyncServiceScope a = fixture.CreateScope(1);
        await using AsyncServiceScope b = fixture.CreateScope(2);
        IOutboxDispatcher<TenantOrdersContext> dispatcherA = a.ServiceProvider.GetRequiredService<IOutboxDispatcher<TenantOrdersContext>>();
        IOutboxDispatcher<TenantOrdersContext> dispatcherB = b.ServiceProvider.GetRequiredService<IOutboxDispatcher<TenantOrdersContext>>();
        fixture.Publisher.Deliver = (_, _) => throw new InvalidOperationException("failure");
        Assert.Equal(1, (await dispatcherA.DispatchAsync(token)).DeadLettered);
        Assert.Equal(first.EventId, Assert.Single(fixture.Publisher.Messages).EventId);
        Assert.Equal(first.EventId, Assert.Single(await dispatcherA.GetDeadLettersAsync(token)).EventId);
        Assert.Empty(await dispatcherB.GetDeadLettersAsync(token));
        Assert.False(await dispatcherB.RequeueDeadLetterAsync(first.EventId, token));

        fixture.Publisher.Deliver = null;
        Assert.Equal(1, (await dispatcherB.DispatchAsync(token)).Published);
        Assert.Contains(fixture.Publisher.Messages, message => message.EventId == second.EventId);
        DateTime cutoff = fixture.Clock.GetUtcNow().UtcDateTime.AddSeconds(1);
        Assert.Equal(0, await dispatcherA.PurgePublishedAsync(cutoff, token));
        Assert.Equal(1, await dispatcherB.PurgePublishedAsync(cutoff, token));
        Assert.True(await dispatcherA.RequeueDeadLetterAsync(first.EventId, token));
        Assert.Equal(1, (await dispatcherA.DispatchAsync(token)).Published);
    }

    [Fact]
    public async Task TenantOutbox_MissingScopeFailsClosed()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<TenantOrdersContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();

        TenantOrdersContext db = scope.ServiceProvider.GetRequiredService<TenantOrdersContext>();
        Assert.Throws<InvalidOperationException>(() => db.EnqueueOutbox(new OrderPlaced("blocked")));
        IOutboxDispatcher<TenantOrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<TenantOrdersContext>>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(token));
    }

    [Fact]
    public async Task Dispatch_PendingChangesOrAmbientTransactionRejected()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        IOutboxDispatcher<OrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        db.EnqueueOutbox(new OrderPlaced("pending"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(token));
        db.ChangeTracker.Clear();

        using TransactionScope transaction = new(TransactionScopeAsyncFlowOption.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(token));
    }

    [Fact]
    public async Task Enqueue_RejectsInvalidMetadataOversizedPayloadAndUnconfiguredContext()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();

        Assert.Throws<ArgumentNullException>(() => db.EnqueueOutbox(null!));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.Empty, "orders", DateTime.UtcNow)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), "orders", DateTime.Now)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), string.Empty, DateTime.UtcNow)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), null!, DateTime.UtcNow)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), new string('a', 129), DateTime.UtcNow)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), "unsafe\nname", DateTime.UtcNow)));
        Assert.Throws<ArgumentException>(() => db.EnqueueOutbox(new OrderPlaced(new string('a', 64 * 1024))));
        Assert.False(db.ChangeTracker.HasChanges());
        db.EnqueueOutbox(new InvalidEvent(Guid.NewGuid(), "item-type_v1:changed.2", DateTime.UtcNow));
        Assert.True(db.ChangeTracker.HasChanges());
        db.ChangeTracker.Clear();

        using OrdersContext disabled = new(new DbContextOptionsBuilder<OrdersContext>().UseSqlite("Data Source=:memory:").Options);
        Assert.Throws<InvalidOperationException>(() => disabled.EnqueueOutbox(new OrderPlaced("blocked")));
        using DbContext ordinary = new(new DbContextOptionsBuilder().UseSqlite("Data Source=:memory:").Options);
        Assert.Throws<InvalidOperationException>(() => ordinary.EnqueueOutbox(new OrderPlaced("blocked")));
    }

    [Fact]
    public async Task Registration_DefaultKeyAndClockWorkWithoutExplicitTimeProvider()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddCraftMultiTenant<KeyType>();
        services.AddCraftDbContext<OrdersContext>(options => options.UseSqlite(connection),
            features => features.UseMultiTenancy<KeyType>().UseTenantOutbox());
        services.AddCraftOutbox<OrdersContext, RecordingPublisher>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        KeyType key = typeof(KeyType) == typeof(Guid)
            ? (KeyType)(object)Guid.NewGuid()
            : (KeyType)Convert.ChangeType(1, typeof(KeyType), CultureInfo.InvariantCulture);
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<KeyType>>().Establish(new(key, "worker"));
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        await db.Database.EnsureCreatedAsync(token);
        db.EnqueueOutbox(new OrderPlaced("default"));
        await db.SaveChangesAsync(token);
        Assert.Equal(1, (await scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>().DispatchAsync(token)).Published);
    }

    [Fact]
    public void Registration_DuplicateAndInvalidLimitsRejected()
    {
        ServiceCollection services = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { BatchSize = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { BatchSize = 501 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { MaximumAttempts = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { MaximumAttempts = 101 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { LeaseDuration = TimeSpan.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { LeaseDuration = TimeSpan.FromHours(2) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { InitialRetryDelay = TimeSpan.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { MaximumRetryDelay = TimeSpan.FromSeconds(1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>(new() { MaximumRetryDelay = TimeSpan.FromDays(2) }));

        services.AddCraftOutbox<OrdersContext, RecordingPublisher>();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftOutbox<OrdersContext, RecordingPublisher>());
    }

    [Fact]
    public void TenantPartition_SnapshotsTypedKeyAndRejectsUnusableKeys()
    {
        Tenant<int> mutable = new(5);
        OutboxFeature feature = OutboxFeature.ForTenant(mutable);
        string partition = feature.Partition;
        mutable.Key = 6;
        Assert.Equal(partition, feature.Partition);
        Assert.NotEqual(partition, OutboxFeature.ForTenant(mutable).Partition);
        Assert.NotEqual(partition, OutboxFeature.ForTenant(new Tenant<long>(5)).Partition);
        Assert.NotEqual(partition, OutboxFeature.ForTenant(new Tenant<string>("5")).Partition);
        Assert.NotEqual(partition, OutboxFeature.ForTenant(new Tenant<Guid>(Guid.NewGuid())).Partition);
        Assert.Throws<InvalidOperationException>(() => OutboxFeature.ForTenant(new Tenant<int>(0)).Partition);
        Assert.Throws<InvalidOperationException>(() => OutboxFeature.ForTenant(new Tenant<string>(" ")).Partition);
        Assert.Throws<InvalidOperationException>(() => OutboxFeature.ForTenant(new Tenant<string>(new string('a', 257))).Partition);
        Assert.Throws<InvalidOperationException>(() => OutboxFeature.ForTenant(new Tenant<int>(3) { IsAvailable = false }).Partition);
        Assert.Throws<NotSupportedException>(() => OutboxFeature.ForTenant(new Tenant<decimal>(1)));
        Assert.Throws<ArgumentNullException>(() => OutboxFeature.ForTenant<string>(null!));
        Assert.Throws<EncoderFallbackException>(() => OutboxFeature.ForTenant(new Tenant<string>("\ud800")));
        Assert.Throws<InvalidOperationException>(() => OutboxFeature.ForTenant(new Tenant<int>(5) { CanGetId = false }).Partition);
    }

    [Fact]
    public void TenantModel_GlobalOrMismatchedOutboxRejected()
    {
        using SqliteConnection connection = new("Data Source=:memory:");
        connection.Open();
        Tenant<long> tenant = new(1);
        DbContextOptionsBuilder<TenantOrdersContext> builder = new();
        builder.UseSqlite(connection);
        builder.UseCraftData(new TenantFeature<long>(tenant), new OutboxFeature());
        using TenantOrdersContext wrong = new(builder.Options);
        Assert.Throws<InvalidOperationException>(() => wrong.EnqueueOutbox(new OrderPlaced("wrong")));

        builder = new();
        builder.UseSqlite(connection);
        builder.UseCraftData(new TenantFeature<long>(tenant), OutboxFeature.ForTenant(tenant));
        using TenantOrdersContext correct = new(builder.Options);
        correct.Database.EnsureCreated();

        // The correctly mapped model is now cached with the same feature types.
        builder = new();
        builder.UseSqlite(connection);
        builder.UseCraftData(new TenantFeature<long>(tenant), OutboxFeature.ForTenant(new Tenant<int>(1)));
        using TenantOrdersContext cachedWrong = new(builder.Options);
        Assert.Throws<InvalidOperationException>(() => cachedWrong.EnqueueOutbox(new OrderPlaced("wrong")));

        builder = new();
        builder.UseSqlite(connection);
        builder.UseCraftData(new TenantFeature<long>(tenant), OutboxFeature.ForTenant(new Tenant<long>(2)));
        using TenantOrdersContext wrongKey = new(builder.Options);
        Assert.Throws<InvalidOperationException>(() => wrongKey.EnqueueOutbox(new OrderPlaced("wrong tenant ID")));

        DbContextOptionsBuilder<OrdersContext> global = new();
        global.UseSqlite(connection);
        global.UseCraftData(new TenantFeature<long>(tenant), new OutboxFeature());
        using OrdersContext globalInTenant = new(global.Options);
        Assert.Throws<InvalidOperationException>(() => globalInTenant.EnqueueOutbox(new OrderPlaced("global in tenant")));

        global = new();
        global.UseSqlite(connection);
        global.UseCraftData(OutboxFeature.ForTenant(tenant));
        using OrdersContext noTenant = new(global.Options);
        Assert.Throws<InvalidOperationException>(() => noTenant.EnqueueOutbox(new OrderPlaced("missing tenant feature")));
    }

    [Fact]
    public async Task Save_DirectMutationOrDifferentPartitionRejected()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.EnqueueOutbox(new OrderPlaced("wrong partition"));
            var row = Assert.Single(db.ChangeTracker.Entries());
            row.Property("Partition").CurrentValue = "other";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        }

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.EnqueueOutbox(new OrderPlaced("immutable"));
            await db.SaveChangesAsync(token);
            var row = Assert.Single(db.ChangeTracker.Entries());
            row.Property("Payload").CurrentValue = "{}";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        }
    }

    private sealed class Tenant<TKey>(TKey key) : ICurrentTenant<TKey> where TKey : notnull
    {
        public TKey Key { get; set; } = key;

        public bool IsAvailable { get; set; } = true;

        public bool CanGetId { get; set; } = true;

        public string? Identifier => Key.ToString();

        public bool TryGetId(out TKey id)
        {
            id = Key;
            return CanGetId;
        }
    }
}
