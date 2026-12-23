using System.Collections.Concurrent;
using System.Text.Json;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Domain.Abstractions;
using Craft.Domain.Events;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs.Tests;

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

public sealed class JobContext(DbContextOptions<JobContext> options) : CraftDbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder model)
        => model.Entity<Order>().HasIndex(order => order.Name).IsUnique();
}

public sealed class TenantJobContext(DbContextOptions<TenantJobContext> options) : CraftDbContext(options)
{
    public DbSet<TenantOrder> Orders => Set<TenantOrder>();
}

public sealed class TextArguments(string value)
{
    public string Value { get; set; } = value;
}

public sealed class ScopeStamp : IDisposable
{
    public Guid Id { get; } = Guid.NewGuid();
    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

public sealed record Invocation(JobExecutionContext Context, string? Text, long? Tenant, ScopeStamp Stamp);

public sealed class JobProbe
{
    public ConcurrentQueue<Invocation> Invocations { get; } = new();
    public Func<Invocation, CancellationToken, Task>? Execute { get; set; }

    public Task RecordAsync(JobExecutionContext context, string? text, ICurrentTenant<long> tenant,
        ScopeStamp stamp, CancellationToken token)
    {
        Invocation invocation = new(context, text, tenant.TryGetId(out long id) ? id : null, stamp);
        Invocations.Enqueue(invocation);
        return Execute?.Invoke(invocation, token) ?? Task.CompletedTask;
    }
}

public sealed class TextJob(JobProbe probe, ICurrentTenant<long> tenant, ScopeStamp stamp) : IBackgroundJob<TextArguments>
{
    public Task ExecuteAsync(TextArguments arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
        => probe.RecordAsync(context, arguments.Value, tenant, stamp, cancellationToken);
}

public sealed class SignalJob(JobProbe probe, ICurrentTenant<long> tenant, ScopeStamp stamp) : IBackgroundJob
{
    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken = default)
        => probe.RecordAsync(context, null, tenant, stamp, cancellationToken);
}

public sealed class UnregisteredJob : IBackgroundJob
{
    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class StoreOrderJob(JobContext db) : IBackgroundJob<TextArguments>
{
    public async Task ExecuteAsync(TextArguments arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (!await db.Orders.AnyAsync(order => order.Name == context.JobId.ToString(), cancellationToken))
        {
            db.Add(new Order { Name = context.JobId.ToString() });
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

public sealed class FallbackPublisher : IOutboxPublisher
{
    public ConcurrentQueue<OutboxMessage> Events { get; } = new();

    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        Events.Enqueue(message);
        return Task.CompletedTask;
    }
}

public sealed class TestEvent : DomainEventBase
{
    public override string EventType => "example.event.v1";
}

public sealed record RawJob(Guid EventId, string EventType, DateTime OccurredOnUtc, JsonElement Arguments) : IDomainEvent;

public sealed class CorruptJob : IDomainEvent
{
    Guid IDomainEvent.EventId { get; } = Guid.NewGuid();
    public Guid EventId { get; } = Guid.NewGuid();
    public string EventType => "craft.jobs:signal.v1";
    public DateTime OccurredOnUtc => DateTime.UnixEpoch;
    public object? Arguments => null;
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan interval) => _now += interval;
}

public sealed class TenantDirectory : ITenantStore<long>, IJobTenantSource
{
    public ConcurrentDictionary<string, TenantInfo<long>> Entries { get; } = new(StringComparer.Ordinal)
    {
        ["main"] = new(1, "main"),
        ["other"] = new(2, "other"),
        ["inactive"] = new(3, "inactive", false)
    };

    public string? FailIdentifier { get; set; }

    public IReadOnlyList<string> Identifiers { get; set; } = ["main", "other", "inactive", "missing"];

    public ValueTask<TenantInfo<long>?> FindAsync(string identifier, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (identifier == FailIdentifier)
            throw new InvalidOperationException("Directory unavailable.");
        Entries.TryGetValue(identifier, out TenantInfo<long>? tenant);
        return ValueTask.FromResult(tenant);
    }

    public Task<IReadOnlyList<string>> GetTenantIdentifiersAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Identifiers);
}

public sealed class JobFixture : IAsyncDisposable
{
    private readonly SqliteConnection? _keeper;

    public JobFixture(bool tenant = false, bool fallback = true, bool hosted = false, OutboxOptions? outbox = null,
        JobWorkerOptions? worker = null, string provider = "Sqlite", string? connection = null,
        Action<IServiceCollection>? customize = null)
    {
        if (provider == "Sqlite")
        {
            connection = $"Data Source=jobs-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Default Timeout=10";
            _keeper = new SqliteConnection(connection);
            _keeper.Open();
        }

        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Probe);
        services.AddSingleton(Fallback);
        services.AddSingleton(Directory);
        services.AddSingleton<ITenantStore<long>>(Directory);
        services.AddScoped<ScopeStamp>();
        services.AddCraftMultiTenant<long>();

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

        if (tenant)
        {
            services.AddCraftDbContext<TenantJobContext>(Configure, features => features.UseMultiTenancy<long>().UseTenantOutbox<long>());
            services.AddCraftTenantJobs<TenantJobContext, long, FallbackPublisher>(jobs => jobs
                .Add<SignalJob>("signal.v1").Add<TextJob, TextArguments>("text.v1"), outbox);
            services.AddCraftTenantJobWorker<TenantJobContext, long, TenantDirectory>(worker, hosted);
        }
        else
        {
            services.AddCraftDbContext<JobContext>(Configure, features => features.UseOutbox());
            void Register(JobRegistrationBuilder<JobContext> jobs)
                => jobs.Add<SignalJob>("signal.v1").Add<TextJob, TextArguments>("text.v1")
                    .Add<StoreOrderJob, TextArguments>("store.v1");

            if (fallback)
                services.AddCraftJobs<JobContext, FallbackPublisher>(Register, outbox);
            else
                services.AddCraftJobs<JobContext>(Register, outbox);

            services.AddCraftJobWorker<JobContext>(worker, hosted);
        }

        customize?.Invoke(services);
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public ServiceProvider Services { get; }
    public TestClock Clock { get; } = new();
    public JobProbe Probe { get; } = new();
    public FallbackPublisher Fallback { get; } = new();
    public TenantDirectory Directory { get; } = new();

    public async Task InitializeAsync<TContext>(CancellationToken token) where TContext : DbContext
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TContext>().Database.EnsureCreatedAsync(token);
    }

    public AsyncServiceScope CreateScope(long? tenant = null, string identifier = "main")
    {
        AsyncServiceScope scope = Services.CreateAsyncScope();
        if (tenant.HasValue)
            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new(tenant.Value, identifier));

        return scope;
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        if (_keeper is not null)
            await _keeper.DisposeAsync();
    }
}
