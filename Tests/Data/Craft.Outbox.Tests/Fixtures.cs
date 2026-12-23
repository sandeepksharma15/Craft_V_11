using System.Collections.Concurrent;
using Craft.Data;
using Craft.Domain.Abstractions;
using Craft.Domain.Events;
using Craft.MultiTenant;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Outbox.Tests;

public sealed class Order
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class TenantOrder : IHasTenant<long>
{
    public int Id { get; set; }
    public long TenantId { get; set; }
}

public sealed class OrdersContext(DbContextOptions<OrdersContext> options) : CraftDbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder model)
        => model.Entity<Order>().HasIndex(order => order.Name).IsUnique();
}

public sealed class TenantOrdersContext(DbContextOptions<TenantOrdersContext> options) : CraftDbContext(options)
{
    public DbSet<TenantOrder> Orders => Set<TenantOrder>();
}

public sealed class OrderPlaced(string name) : DomainEventBase
{
    public override string EventType => "orders.placed.v1";
    public string Name { get; } = name;
}

public sealed record InvalidEvent(Guid EventId, string EventType, DateTime OccurredOnUtc) : IDomainEvent;

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan interval) => _now += interval;
}

public sealed class RecordingPublisher : IOutboxPublisher
{
    public ConcurrentQueue<OutboxMessage> Messages { get; } = new();
    public Func<OutboxMessage, CancellationToken, Task>? Deliver { get; set; }

    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        Messages.Enqueue(message);
        return Deliver?.Invoke(message, cancellationToken) ?? Task.CompletedTask;
    }
}

public sealed class OutboxFixture : IAsyncDisposable
{
    #region Fields

    private readonly SqliteConnection? _keeper;

    #endregion

    #region Constructors

    public OutboxFixture(string provider = "Sqlite", string? connection = null, OutboxOptions? options = null)
    {
        if (provider == "Sqlite")
        {
            connection = $"Data Source=outbox-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Default Timeout=10";
            _keeper = new SqliteConnection(connection);
            _keeper.Open();
        }

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddCraftMultiTenant<long>();
        services.AddSingleton(Publisher);

        void Configure(DbContextOptionsBuilder builder)
        {
            _ = provider switch
            {
                "Sqlite" => builder.UseSqlite(connection),
                "SqlServer" => builder.UseSqlServer(connection),
                "PostgreSql" => builder.UseNpgsql(connection),
                _ => throw new ArgumentOutOfRangeException(nameof(provider))
            };
        }

        services.AddCraftDbContext<OrdersContext>(Configure, features => features.UseOutbox());
        services.AddCraftDbContext<TenantOrdersContext>(Configure, features => features.UseMultiTenancy<long>().UseTenantOutbox<long>());
        services.AddCraftOutbox<OrdersContext, RecordingPublisher>(options);
        services.AddCraftOutbox<TenantOrdersContext, RecordingPublisher>(options);
        Services = services.BuildServiceProvider();
    }

    #endregion

    #region Properties

    public ServiceProvider Services { get; }
    public TestClock Clock { get; } = new();
    public RecordingPublisher Publisher { get; } = new();

    #endregion

    #region Methods

    public async Task InitializeAsync<TContext>(CancellationToken token) where TContext : DbContext
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        TContext db = scope.ServiceProvider.GetRequiredService<TContext>();
        await db.Database.EnsureCreatedAsync(token);
    }

    public AsyncServiceScope CreateScope(long? tenant = null)
    {
        AsyncServiceScope scope = Services.CreateAsyncScope();
        if (tenant.HasValue)
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(tenant.Value, "test"));

        return scope;
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        if (_keeper is not null)
            await _keeper.DisposeAsync();
    }

    #endregion
}
