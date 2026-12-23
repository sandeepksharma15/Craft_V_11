using System.Collections.Concurrent;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Jobs;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Craft.Notifications.Tests;

public sealed class NotificationStorageTests
{
    private static NotificationRequest<long> Request => new(1, "orders", "Order ready", "Collect your order");
    private static NotificationRequest<long> Both => Request with { Channels = NotificationChannel.InApp | NotificationChannel.Email };

    [Fact]
    public async Task Queue_IndependentChannelsRetryWithStableIdsAndPreferencesAtDelivery()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        Guid id;
        await using (AsyncServiceScope producer = fixture.Scope())
        {
            NotificationContext db = producer.ServiceProvider.GetRequiredService<NotificationContext>();
            db.Orders.Add(new() { Name = "order" });
            id = producer.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>()
                .Queue(Both, fixture.Clock.GetUtcNow().AddSeconds(5)).Value;
            Assert.Empty(fixture.Probe.Attempts);
            await db.SaveChangesAsync(token);
        }

        // Consent created after queueing is evaluated when the job executes.
        await SetAsync(fixture, new(NotificationChannel.InApp | NotificationChannel.Email), token);
        fixture.Probe.Fail = true;
        IJobWorker<NotificationContext> worker = fixture.Services.GetRequiredService<IJobWorker<NotificationContext>>();
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Clock.Advance(5);
        var first = (await worker.RunOnceAsync(token)).Delivery;
        Assert.Equal(1, first.Published);
        Assert.Equal(1, first.Retried);
        Guid failedId = Assert.Single(fixture.Probe.Attempts);
        Assert.NotEqual(id, failedId);

        await using (AsyncServiceScope owner = fixture.Scope())
        {
            INotificationInbox<long> inbox = owner.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.Equal(id, Assert.Single(await inbox.ListAsync(cancellationToken: token)).Id);
            Assert.Equal(1, await inbox.GetUnreadCountAsync(token));
            Assert.True(await inbox.MarkReadAsync(id, token));
            Assert.True(await inbox.MarkReadAsync(id, token));
            Assert.Empty(await inbox.ListAsync(cancellationToken: token));
            Assert.NotNull(Assert.Single(await inbox.ListAsync(includeRead: true, cancellationToken: token)).ReadOnUtc);
        }

        fixture.Clock.Advance(2);
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.DeadLettered);
        Assert.All(fixture.Probe.Attempts, attempt => Assert.Equal(failedId, attempt));
        await using (AsyncServiceScope maintenance = fixture.Scope())
        {
            var dispatcher = maintenance.ServiceProvider.GetRequiredService<IOutboxDispatcher<NotificationContext>>();
            Assert.Equal(failedId, Assert.Single(await dispatcher.GetDeadLettersAsync(token)).EventId);
            Assert.True(await dispatcher.RequeueDeadLetterAsync(failedId, token));
        }

        // Revoke consent before replay. A suppressed delivery succeeds without calling the provider.
        await SetAsync(fixture, new(NotificationChannel.InApp), token);
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(2, fixture.Probe.Attempts.Count);
        await using AsyncServiceScope inspect = fixture.Scope();
        var finalInbox = inspect.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
        Assert.Equal(id, Assert.Single(await finalInbox.ListAsync(true, cancellationToken: token)).Id);
        Assert.Equal(0, await finalInbox.GetUnreadCountAsync(token));
    }

    [Fact]
    public async Task Queue_RollbackAndFailedSaveDiscardAllChannelJobs()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        await using (AsyncServiceScope producer = fixture.Scope())
        {
            NotificationContext db = producer.ServiceProvider.GetRequiredService<NotificationContext>();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
            db.Orders.Add(new() { Name = "rollback" });
            Assert.True(producer.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>().Queue(Both).IsSuccess);
            await db.SaveChangesAsync(token);
            await transaction.RollbackAsync(token);
        }
        await using (AsyncServiceScope producer = fixture.Scope())
        {
            NotificationContext db = producer.ServiceProvider.GetRequiredService<NotificationContext>();
            var queue = producer.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>();
            Assert.True(queue.Queue(Both, notificationId: Guid.Empty).IsFailure);
            Assert.True(queue.Queue(Both with { Channels = NotificationChannel.InApp | NotificationChannel.Push }).IsFailure);
            Assert.False(db.ChangeTracker.HasChanges());
            db.Orders.AddRange(new Order { Name = "duplicate" }, new Order { Name = "duplicate" });
            Assert.True(queue.Queue(Both).IsSuccess);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        Assert.Equal(0, (await fixture.Services.GetRequiredService<IJobWorker<NotificationContext>>().RunOnceAsync(token)).Delivery.Published);
        Assert.Empty(fixture.Probe.Attempts);
        await using AsyncServiceScope inspect = fixture.Scope();
        Assert.Empty(await inspect.ServiceProvider.GetRequiredService<NotificationContext>().Orders.ToListAsync(token));
    }

    [Fact]
    public async Task Storage_CategoryOverridesDefaultAndPreferenceWritesAreExplicit()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        await using (AsyncServiceScope producer = fixture.Scope())
        {
            var preferences = producer.ServiceProvider.GetRequiredService<INotificationPreferences<long>>();
            var reader = producer.ServiceProvider.GetRequiredService<INotificationPreferenceReader<long>>();
            Assert.Null(await preferences.GetAsync(cancellationToken: token));
            Assert.Null(await reader.FindAsync(1, "orders", token));
            await preferences.SetAsync(new(NotificationChannel.Email), cancellationToken: token);
            await preferences.SetAsync(new(NotificationChannel.InApp, NotificationPriority.High), "orders", token);
            await preferences.SetAsync(new(NotificationChannel.None), "orders", token);
            Assert.Null(await reader.FindAsync(1, "orders", token));
            await producer.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
            Assert.Equal(new(NotificationChannel.None), await preferences.GetAsync("orders", token));
            Assert.Equal(new(NotificationChannel.None), await reader.FindAsync(1, "orders", token));
            Assert.Equal(new(NotificationChannel.Email), await reader.FindAsync(1, "other", token));
            Assert.Null(await reader.FindAsync(2, "orders", token));
            await Assert.ThrowsAsync<ArgumentException>(() => preferences.SetAsync(new((NotificationChannel)128), cancellationToken: token));
            await Assert.ThrowsAsync<ArgumentException>(() => preferences.GetAsync("INVALID", token));
            await Assert.ThrowsAsync<ArgumentException>(() => reader.FindAsync(0, "orders", token));
            await Assert.ThrowsAsync<ArgumentException>(() => reader.FindAsync(1, "", token));
            await preferences.SetAsync(new(NotificationChannel.InApp), "orders", token);
            await producer.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
            Assert.Equal(new(NotificationChannel.InApp), await reader.FindAsync(1, "orders", token));
        }
        await using AsyncServiceScope other = fixture.Scope(2);
        Assert.Null(await other.ServiceProvider.GetRequiredService<INotificationPreferences<long>>().GetAsync(cancellationToken: token));
    }

    [Fact]
    public async Task Storage_UserIsolationIdempotentReplayAndDismissal()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        NotificationDelivery<long> delivery = new(Guid.NewGuid(), Guid.NewGuid(), NotificationChannel.InApp, Request);
        await using (AsyncServiceScope first = fixture.Scope())
        {
            var service = first.ServiceProvider.GetRequiredService<INotificationService<long>>();
            Assert.True((await service.DeliverAsync(delivery, token)).IsSuccess);
            Assert.True((await service.DeliverAsync(delivery, token)).IsSuccess);
            Assert.True((await service.DeliverAsync(delivery with { Request = Request with { Message = "different" } }, token)).IsFailure);
            INotificationInbox<long> inbox = first.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.Equal(delivery.NotificationId, Assert.Single(await inbox.ListAsync(cancellationToken: token)).Id);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => inbox.ListAsync(page: 0, cancellationToken: token));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => inbox.ListAsync(pageSize: 101, cancellationToken: token));
        }
        await using (AsyncServiceScope other = fixture.Scope(2))
        {
            INotificationInbox<long> inbox = other.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.Empty(await inbox.ListAsync(true, cancellationToken: token));
            Assert.False(await inbox.MarkReadAsync(delivery.NotificationId, token));
            Assert.False(await inbox.DismissAsync(delivery.NotificationId, token));
        }
        await using (AsyncServiceScope anonymous = fixture.Scope(0))
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => anonymous.ServiceProvider.GetRequiredService<INotificationInbox<long>>().GetUnreadCountAsync(token));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => anonymous.ServiceProvider.GetRequiredService<INotificationPreferences<long>>().SetAsync(new(), cancellationToken: token));
        }
        await using (AsyncServiceScope owner = fixture.Scope())
        {
            var inbox = owner.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.True(await inbox.DismissAsync(delivery.NotificationId, token));
            Assert.False(await inbox.DismissAsync(delivery.NotificationId, token));
            Assert.False(await inbox.MarkReadAsync(delivery.NotificationId, token));
            Assert.True((await owner.ServiceProvider.GetRequiredService<INotificationService<long>>().DeliverAsync(delivery, token)).IsSuccess);
            Assert.Empty(await inbox.ListAsync(true, cancellationToken: token));
        }
    }

    [Fact]
    public async Task DirectDelivery_RefusesDirtyOrTransactionalContext()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        await using AsyncServiceScope owner = fixture.Scope();
        NotificationContext db = owner.ServiceProvider.GetRequiredService<NotificationContext>();
        var service = owner.ServiceProvider.GetRequiredService<INotificationService<long>>();
        NotificationDelivery<long> delivery = new(Guid.NewGuid(), Guid.NewGuid(), NotificationChannel.InApp, Request);
        db.Orders.Add(new() { Name = "not committed" });
        Assert.True((await service.DeliverAsync(delivery, token)).IsFailure);
        db.ChangeTracker.Clear();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
        Assert.True((await service.DeliverAsync(delivery, token)).IsFailure);
        await transaction.RollbackAsync(token);
        Assert.Empty(await db.Orders.ToListAsync(token));
    }

    [Fact]
    public async Task Storage_TenantScopeUsesCurrentContextEvenWhenEfModelIsCached()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new(tenant: true);
        await fixture.InitializeAsync(token);
        NotificationDelivery<long> delivery = new(Guid.NewGuid(), Guid.NewGuid(), NotificationChannel.InApp, Request);
        await using (AsyncServiceScope main = fixture.Scope(tenant: 1))
        {
            Assert.True((await main.ServiceProvider.GetRequiredService<INotificationService<long>>().DeliverAsync(delivery, token)).IsSuccess);
            await main.ServiceProvider.GetRequiredService<INotificationPreferences<long>>().SetAsync(new(NotificationChannel.None), cancellationToken: token);
            await main.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
        }
        await using (AsyncServiceScope other = fixture.Scope(tenant: 2))
        {
            var inbox = other.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.Empty(await inbox.ListAsync(true, cancellationToken: token));
            Assert.False(await inbox.MarkReadAsync(delivery.NotificationId, token));
            Assert.False(await inbox.DismissAsync(delivery.NotificationId, token));
            Assert.Null(await other.ServiceProvider.GetRequiredService<INotificationPreferences<long>>().GetAsync(cancellationToken: token));
            NotificationDelivery<long> otherDelivery = delivery with { NotificationId = Guid.NewGuid(), DeliveryId = Guid.NewGuid() };
            Assert.True((await other.ServiceProvider.GetRequiredService<INotificationService<long>>().DeliverAsync(otherDelivery, token)).IsSuccess);
            Assert.Equal(otherDelivery.NotificationId, Assert.Single(await inbox.ListAsync(cancellationToken: token)).Id);
        }
        await using AsyncServiceScope noTenant = fixture.Scope();
        await Assert.ThrowsAsync<InvalidOperationException>(() => noTenant.ServiceProvider.GetRequiredService<INotificationInbox<long>>().GetUnreadCountAsync(token));
    }

    [Fact]
    public async Task Queue_DuplicateOccurrenceAndMismatchedJobIdAreRejected()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using NotificationFixture fixture = new();
        await fixture.InitializeAsync(token);
        Guid id = Guid.NewGuid();
        await using (AsyncServiceScope first = fixture.Scope())
        {
            Assert.Equal(id, first.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>()
                .Queue(Both, notificationId: id).Value);
            await first.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
        }
        await using (AsyncServiceScope duplicate = fixture.Scope())
        {
            var db = duplicate.ServiceProvider.GetRequiredService<NotificationContext>();
            db.Orders.Add(new() { Name = "duplicate occurrence" });
            Assert.True(duplicate.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>()
                .Queue(Both, notificationId: id).IsSuccess);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }
        await using AsyncServiceScope inspect = fixture.Scope();
        Assert.Empty(await inspect.ServiceProvider.GetRequiredService<NotificationContext>().Orders.ToListAsync(token));
        var job = new NotificationDeliveryJob<long>(inspect.ServiceProvider.GetRequiredService<INotificationService<long>>());
        await Assert.ThrowsAsync<InvalidOperationException>(() => job.ExecuteAsync(
            new(id, Guid.NewGuid(), NotificationChannel.InApp, Request), new(Guid.NewGuid(), "notifications.deliver.v1", DateTime.UtcNow, 1), token));
        Assert.Equal(2, (await fixture.Services.GetRequiredService<IJobWorker<NotificationContext>>().RunOnceAsync(token)).Delivery.Published);
    }

    [Fact]
    public void Registration_DefaultKeyConvenienceAndStorageConflict()
    {
        ServiceCollection services = new();
        services.AddCraftNotifications(channels => channels.AddInApp<NotificationContext>().AddEmail());
        services.AddCraftNotificationStorage<NotificationContext>();
        services.AddCraftNotificationQueue<NotificationContext>();
        services.AddCraftJobs<NotificationContext>(jobs => jobs.AddNotificationDelivery());
        Assert.Throws<InvalidOperationException>(() => services.AddCraftNotificationStorage<NotificationContext>());
        Assert.Contains(services, d => d.ServiceType == typeof(INotificationQueue<NotificationContext, KeyType>));
        _ = new CraftDataBuilder().UseTenantNotifications();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Storage_RejectsMissingFeatureOrGlobalStorageOnTenantContext(bool globalOnTenant)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        ServiceCollection services = new();
        services.AddCraftMultiTenant<long>();
        services.AddScoped<Actor>(_ => new() { Id = 1 });
        services.AddScoped<ICurrentUser<long>>(p => p.GetRequiredService<Actor>());
        services.AddCraftDbContext<NotificationContext>(options => options.UseSqlite("Data Source=:memory:"),
            features =>
            {
                if (globalOnTenant)
                    features.UseMultiTenancy<long>().UseNotifications();
            });
        services.AddCraftNotificationStorage<NotificationContext, long>();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(1, "main"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<INotificationInbox<long>>().GetUnreadCountAsync(token));
    }

    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = ["Sqlite"];
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER")))
            providers.Add("SqlServer");
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"))
            || Environment.GetEnvironmentVariable("CRAFT_REQUIRE_POSTGRESQL") == "1")
            providers.Add("PostgreSql");
        return providers;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task Provider_PersistsInboxAndPreferencesThroughRealDatabase(string provider)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        string? connection = null;
        if (provider == "SqlServer")
        {
            SqlConnectionStringBuilder builder = new(Environment.GetEnvironmentVariable("CRAFT_TEST_SQLSERVER"));
            Assert.StartsWith("craft_test_", builder.InitialCatalog);
            builder.InitialCatalog = "craft_test_notifications";
            connection = builder.ConnectionString;
        }
        if (provider == "PostgreSql")
        {
            NpgsqlConnectionStringBuilder builder = new(Environment.GetEnvironmentVariable("CRAFT_TEST_POSTGRESQL"));
            Assert.Equal("craft_test_notifications_postgresql", builder.Database);
            connection = builder.ConnectionString;
        }

        await using NotificationFixture fixture = new(provider: provider, connection: connection);
        await using AsyncServiceScope setup = fixture.Scope();
        NotificationContext db = setup.ServiceProvider.GetRequiredService<NotificationContext>();
        await db.Database.EnsureDeletedAsync(token);
        await db.Database.EnsureCreatedAsync(token);
        try
        {
            await SetAsync(fixture, new(NotificationChannel.InApp), token);
            Guid id;
            await using (AsyncServiceScope producer = fixture.Scope())
            {
                id = producer.ServiceProvider.GetRequiredService<INotificationQueue<NotificationContext, long>>().Queue(Both).Value;
                await producer.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
            }
            Assert.Equal(2, (await fixture.Services.GetRequiredService<IJobWorker<NotificationContext>>().RunOnceAsync(token)).Delivery.Published);
            await using AsyncServiceScope owner = fixture.Scope();
            var inbox = owner.ServiceProvider.GetRequiredService<INotificationInbox<long>>();
            Assert.Equal(id, Assert.Single(await inbox.ListAsync(cancellationToken: token)).Id);
            Assert.True(await inbox.MarkReadAsync(id, token));
            Assert.Equal(0, await inbox.GetUnreadCountAsync(token));
            Assert.True(await inbox.DismissAsync(id, token));
            Assert.Empty(await inbox.ListAsync(true, cancellationToken: token));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static async Task SetAsync(NotificationFixture fixture, NotificationPreference preference, CancellationToken token)
    {
        await using AsyncServiceScope scope = fixture.Scope();
        await scope.ServiceProvider.GetRequiredService<INotificationPreferences<long>>().SetAsync(preference, cancellationToken: token);
        await scope.ServiceProvider.GetRequiredService<NotificationContext>().SaveChangesAsync(token);
    }
}

public sealed class Order
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class NotificationContext(DbContextOptions<NotificationContext> options) : CraftDbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    protected override void ConfigureModel(ModelBuilder model) => model.Entity<Order>().HasIndex(order => order.Name).IsUnique();
}

public sealed class Actor : ICurrentUser<long>
{
    public long Id { get; set; }
    public bool IsAuthenticated => Id != 0;
    public string? Name => null;
    public bool TryGetId(out long id) { id = Id; return IsAuthenticated; }
}

public sealed class NotificationProbe
{
    public ConcurrentQueue<Guid> Attempts { get; } = new();
    public bool Fail { get; set; }
}

public sealed class ProbeChannel(NotificationProbe probe) : INotificationChannel<long>
{
    public Task DeliverAsync(NotificationDelivery<long> delivery, CancellationToken cancellationToken = default)
    {
        probe.Attempts.Enqueue(delivery.DeliveryId);
        return probe.Fail ? Task.FromException(new InvalidOperationException("provider error")) : Task.CompletedTask;
    }
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(int seconds) => _now = _now.AddSeconds(seconds);
}

public sealed class NotificationFixture : IAsyncDisposable
{
    private readonly SqliteConnection? _keeper;
    private readonly bool _tenant;

    public NotificationFixture(bool tenant = false, string provider = "Sqlite", string? connection = null)
    {
        _tenant = tenant;
        if (provider == "Sqlite")
        {
            connection = $"Data Source=notifications-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
            _keeper = new(connection);
            _keeper.Open();
        }

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Probe);
        services.AddScoped<Actor>();
        services.AddScoped<ICurrentUser<long>>(p => p.GetRequiredService<Actor>());
        if (tenant)
            services.AddCraftMultiTenant<long>();
        services.AddCraftDbContext<NotificationContext>(options =>
        {
            if (provider == "SqlServer") options.UseSqlServer(connection);
            else if (provider == "PostgreSql") options.UseNpgsql(connection);
            else options.UseSqlite(connection);
        }, features =>
        {
            if (tenant) features.UseMultiTenancy<long>().UseTenantOutbox<long>().UseTenantNotifications<long>();
            else features.UseOutbox().UseNotifications();
        });
        services.AddCraftNotifications<long>(channels => channels.AddInApp<NotificationContext, long>().Add<ProbeChannel>(NotificationChannel.Email));
        services.AddCraftNotificationStorage<NotificationContext, long>();
        if (!tenant)
        {
            services.AddCraftJobs<NotificationContext>(jobs => jobs.AddNotificationDelivery<NotificationContext, long>(),
                new OutboxOptions { MaximumAttempts = 2, InitialRetryDelay = TimeSpan.FromSeconds(2) });
            services.AddCraftNotificationQueue<NotificationContext, long>();
            services.AddCraftJobWorker<NotificationContext>(runHosted: false);
        }
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public ServiceProvider Services { get; }
    public NotificationProbe Probe { get; } = new();
    public TestClock Clock { get; } = new();

    public AsyncServiceScope Scope(long user = 1, long? tenant = null)
    {
        AsyncServiceScope scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<Actor>().Id = user;
        if (_tenant && tenant is long id)
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(id, id.ToString()));
        return scope;
    }

    public async Task InitializeAsync(CancellationToken token)
    {
        await using AsyncServiceScope scope = Scope(tenant: _tenant ? 1 : null);
        await scope.ServiceProvider.GetRequiredService<NotificationContext>().Database.EnsureCreatedAsync(token);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        if (_keeper is not null)
            await _keeper.DisposeAsync();
    }
}
