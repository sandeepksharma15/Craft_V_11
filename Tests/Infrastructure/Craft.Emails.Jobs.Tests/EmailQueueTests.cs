using System.Collections.Concurrent;
using Craft.Data;
using Craft.Jobs;
using Craft.Outbox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Emails.Jobs.Tests;

public sealed class EmailQueueTests
{
    private static MailRequest Message() => new(["recipient@example.test"], "Order confirmation") { TextBody = "Order ready" };

    [Fact]
    public async Task Queue_StagesSnapshotWithBusinessWriteAndHonorsDelay()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using EmailFixture fixture = new();
        await fixture.InitializeAsync(token);
        string[] recipients = ["recipient@example.test"];
        byte[] data = [1, 2, 3];
        MailRequest message = Message() with { To = recipients, Attachments = [new("order.txt", data)] };
        Guid id = Guid.NewGuid();

        await using (AsyncServiceScope producer = fixture.Services.CreateAsyncScope())
        {
            EmailContext db = producer.ServiceProvider.GetRequiredService<EmailContext>();
            db.Orders.Add(new Order { Name = "delayed order" });
            IEmailQueue<EmailContext> queue = producer.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>();
            Assert.Equal(id, queue.Queue(message, fixture.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5)).AddSeconds(10), id).Value);
            recipients[0] = "mutated@example.test";
            data[0] = 99;
            Assert.Empty(fixture.Probe.Attempts);
            await db.SaveChangesAsync(token);
        }

        IJobWorker<EmailContext> worker = fixture.Services.GetRequiredService<IJobWorker<EmailContext>>();
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);

        DeliveryAttempt attempt = Assert.Single(fixture.Probe.Attempts);
        Assert.Equal(id, attempt.Id);
        Assert.Equal("recipient@example.test", Assert.Single(attempt.Request.To));
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(attempt.Request.Attachments).Content);
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        await using AsyncServiceScope inspect = fixture.Services.CreateAsyncScope();
        Assert.Equal("delayed order", (await inspect.ServiceProvider.GetRequiredService<EmailContext>().Orders.SingleAsync(token)).Name);
    }

    [Fact]
    public async Task Queue_RollbackAndFailedBusinessSaveDoNotDeliver()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using EmailFixture fixture = new();
        await fixture.InitializeAsync(token);

        await using (AsyncServiceScope producer = fixture.Services.CreateAsyncScope())
        {
            EmailContext db = producer.ServiceProvider.GetRequiredService<EmailContext>();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
            db.Orders.Add(new Order { Name = "rolled back" });
            Assert.True(producer.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>().Queue(Message()).IsSuccess);
            await db.SaveChangesAsync(token);
            await transaction.RollbackAsync(token);
        }

        await using (AsyncServiceScope producer = fixture.Services.CreateAsyncScope())
        {
            EmailContext db = producer.ServiceProvider.GetRequiredService<EmailContext>();
            db.Orders.AddRange(new Order { Name = "duplicate" }, new Order { Name = "duplicate" });
            Assert.True(producer.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>().Queue(Message()).IsSuccess);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        IJobWorker<EmailContext> worker = fixture.Services.GetRequiredService<IJobWorker<EmailContext>>();
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Empty(fixture.Probe.Attempts);
        await using AsyncServiceScope inspect = fixture.Services.CreateAsyncScope();
        Assert.Empty(await inspect.ServiceProvider.GetRequiredService<EmailContext>().Orders.ToListAsync(token));
    }

    [Fact]
    public async Task Queue_FailedProviderRetriesAndDeadLettersWithStableDeliveryId()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using EmailFixture fixture = new(new OutboxOptions { MaximumAttempts = 2, InitialRetryDelay = TimeSpan.FromSeconds(2) });
        await fixture.InitializeAsync(token);
        fixture.Probe.Fail = true;
        Guid id;

        await using (AsyncServiceScope producer = fixture.Services.CreateAsyncScope())
        {
            id = producer.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>().Queue(Message()).Value;
            await producer.ServiceProvider.GetRequiredService<EmailContext>().SaveChangesAsync(token);
        }

        IJobWorker<EmailContext> worker = fixture.Services.GetRequiredService<IJobWorker<EmailContext>>();
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Retried);
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.DeadLettered);

        await using AsyncServiceScope maintenance = fixture.Services.CreateAsyncScope();
        IOutboxDispatcher<EmailContext> dispatcher = maintenance.ServiceProvider.GetRequiredService<IOutboxDispatcher<EmailContext>>();
        OutboxDeadLetter dead = Assert.Single(await dispatcher.GetDeadLettersAsync(token));
        Assert.Equal(id, dead.EventId);
        Assert.Equal("craft.jobs:email.send.v1", dead.EventType);
        Assert.Equal(2, dead.Attempts);

        fixture.Probe.Fail = false;
        Assert.True(await dispatcher.RequeueDeadLetterAsync(id, token));
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(3, fixture.Probe.Attempts.Count);
        Assert.All(fixture.Probe.Attempts, attempt => Assert.Equal(id, attempt.Id));
        Assert.Equal(3, fixture.Probe.Attempts.Select(attempt => attempt.ScopeId).Distinct().Count());
        Assert.Empty(await dispatcher.GetDeadLettersAsync(token));
    }

    [Fact]
    public async Task Queue_RejectsInvalidMessagesAndOversizeWithoutStaging()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using EmailFixture fixture = new();
        await fixture.InitializeAsync(token);
        await using AsyncServiceScope scope = fixture.Services.CreateAsyncScope();
        IEmailQueue<EmailContext> queue = scope.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>();
        EmailContext db = scope.ServiceProvider.GetRequiredService<EmailContext>();

        Assert.Equal("email.invalid", Assert.Single(queue.Queue(Message() with { To = [] }).Errors).Code);
        Assert.Equal("deliveryId", Assert.Single(queue.Queue(Message(), deliveryId: Guid.Empty).Errors).Target);
        Assert.Equal("email.queue_size", Assert.Single(queue.Queue(Message() with { TextBody = new string('a', 70_000) }).Errors).Code);
        Assert.Equal("email.queue_size", Assert.Single(queue.Queue(Message() with
        {
            Attachments = [new("big.bin", new byte[50 * 1024])]
        }).Errors).Code);
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Empty(fixture.Probe.Attempts);
    }

    [Fact]
    public async Task Queue_DuplicateIdsFailBusinessSaveAtomically()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using EmailFixture fixture = new();
        await fixture.InitializeAsync(token);
        Guid id = Guid.NewGuid();
        await using (AsyncServiceScope first = fixture.Services.CreateAsyncScope())
        {
            Assert.True(first.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>().Queue(Message(), deliveryId: id).IsSuccess);
            await first.ServiceProvider.GetRequiredService<EmailContext>().SaveChangesAsync(token);
        }

        await using (AsyncServiceScope duplicate = fixture.Services.CreateAsyncScope())
        {
            EmailContext db = duplicate.ServiceProvider.GetRequiredService<EmailContext>();
            db.Orders.Add(new Order { Name = "must rollback" });
            Assert.True(duplicate.ServiceProvider.GetRequiredService<IEmailQueue<EmailContext>>().Queue(Message(), deliveryId: id).IsSuccess);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        await using AsyncServiceScope inspect = fixture.Services.CreateAsyncScope();
        Assert.Empty(await inspect.ServiceProvider.GetRequiredService<EmailContext>().Orders.ToListAsync(token));
        Assert.Equal(1, (await fixture.Services.GetRequiredService<IJobWorker<EmailContext>>().RunOnceAsync(token)).Delivery.Published);
    }
}

public sealed class Order
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class EmailContext(DbContextOptions<EmailContext> options) : CraftDbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder model)
        => model.Entity<Order>().HasIndex(order => order.Name).IsUnique();
}

public sealed record DeliveryAttempt(Guid Id, MailRequest Request, Guid ScopeId);

public sealed class DeliveryProbe
{
    public ConcurrentQueue<DeliveryAttempt> Attempts { get; } = new();
    public bool Fail { get; set; }
}

public sealed class ProbeProvider(DeliveryProbe probe) : IEmailProvider
{
    private readonly Guid _scopeId = Guid.NewGuid();

    public Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        probe.Attempts.Enqueue(new(deliveryId, request, _scopeId));

        return probe.Fail ? Task.FromException(new InvalidOperationException("private provider failure")) : Task.CompletedTask;
    }
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan interval) => _now += interval;
}

public sealed class EmailFixture : IAsyncDisposable
{
    private readonly SqliteConnection _keeper;

    public EmailFixture(OutboxOptions? outbox = null)
    {
        string connection = $"Data Source=emails-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
        _keeper = new SqliteConnection(connection);
        _keeper.Open();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Probe);
        services.AddCraftDbContext<EmailContext>(options => options.UseSqlite(connection), features => features.UseOutbox());
        services.AddCraftEmails<ProbeProvider>();
        services.AddCraftJobs<EmailContext>(jobs => jobs.AddEmailDelivery(), outbox);
        services.AddCraftEmailQueue<EmailContext>();
        services.AddCraftJobWorker<EmailContext>(runHosted: false);
        Services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    public ServiceProvider Services { get; }
    public DeliveryProbe Probe { get; } = new();
    public TestClock Clock { get; } = new();

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<EmailContext>().Database.EnsureCreatedAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await _keeper.DisposeAsync();
    }
}
