using System.Text.Json;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs.Tests;

public sealed class JobTests
{
    [Fact]
    public async Task Schedule_OnlyCommittedSnapshotRunsAtNotBeforeWithStableIdentity()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new();
        await fixture.InitializeAsync<JobContext>(token);
        IJobWorker<JobContext> worker = fixture.Services.GetRequiredService<IJobWorker<JobContext>>();
        TextArguments arguments = new("original");
        Guid id = Guid.NewGuid();
        DateTimeOffset scheduled = fixture.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5.5)).AddMinutes(5);

        ScopeStamp schedulingScope;
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            schedulingScope = scope.ServiceProvider.GetRequiredService<ScopeStamp>();
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            IJobScheduler<JobContext> scheduler = scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>();
            db.Add(new Order { Name = "business" });
            Assert.Equal(id, scheduler.Schedule<TextJob, TextArguments>(arguments, scheduled, id));
            arguments.Value = "mutated";

            Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
            await db.SaveChangesAsync(token);
        }

        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Invocation invocation = Assert.Single(fixture.Probe.Invocations);
        Assert.Equal(id, invocation.Context.JobId);
        Assert.Equal("text.v1", invocation.Context.JobName);
        Assert.Equal("original", invocation.Text);
        Assert.Equal(1, invocation.Context.Attempt);
        Assert.NotEqual(schedulingScope.Id, invocation.Stamp.Id);
        Assert.True(invocation.Stamp.Disposed);
        Assert.Null(invocation.Tenant);
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);

        await using AsyncServiceScope read = fixture.CreateScope();
        Assert.Equal(1, await read.ServiceProvider.GetRequiredService<JobContext>().Orders.CountAsync(token));
    }

    [Fact]
    public async Task Schedule_OuterRollbackAndDuplicateIdDoNotDeliverAdditionalWork()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new();
        await fixture.InitializeAsync<JobContext>(token);
        Guid id = Guid.NewGuid();

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
            db.Add(new Order { Name = "rollback" });
            scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>(jobId: id);
            await db.SaveChangesAsync(token);
            await transaction.RollbackAsync(token);
        }

        IJobWorker<JobContext> worker = fixture.Services.GetRequiredService<IJobWorker<JobContext>>();
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>(jobId: id);
            await scope.ServiceProvider.GetRequiredService<JobContext>().SaveChangesAsync(token);
        }

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            db.Add(new Order { Name = "duplicate rollback" });
            scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>(jobId: id);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.Equal(id, Assert.Single(fixture.Probe.Invocations).Context.JobId);
        await using AsyncServiceScope inspect = fixture.CreateScope();
        Assert.Empty(await inspect.ServiceProvider.GetRequiredService<JobContext>().Orders.ToListAsync(token));
    }

    [Fact]
    public async Task Retry_ReusesIdAndFreshScopeAndExhaustedJobCanBeRequeued()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(outbox: new() { MaximumAttempts = 2, InitialRetryDelay = TimeSpan.FromSeconds(1) });
        await fixture.InitializeAsync<JobContext>(token);
        fixture.Probe.Execute = (_, _) => throw new InvalidOperationException("private failure");

        Guid id;
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            id = scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>();
            await scope.ServiceProvider.GetRequiredService<JobContext>().SaveChangesAsync(token);
        }

        IJobWorker<JobContext> worker = fixture.Services.GetRequiredService<IJobWorker<JobContext>>();
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Retried);
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Retried);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.DeadLettered);
        Assert.Equal(new[] { 1, 2 }, fixture.Probe.Invocations.Select(item => item.Context.Attempt));
        Assert.Equal(2, fixture.Probe.Invocations.Select(item => item.Stamp.Id).Distinct().Count());

        await using AsyncServiceScope maintenance = fixture.CreateScope();
        IOutboxDispatcher<JobContext> dispatcher = maintenance.ServiceProvider.GetRequiredService<IOutboxDispatcher<JobContext>>();
        Assert.Equal("craft.jobs:signal.v1", Assert.Single(await dispatcher.GetDeadLettersAsync(token)).EventType);
        Assert.True(await dispatcher.RequeueDeadLetterAsync(id, token));

        fixture.Probe.Execute = null;
        Assert.Equal(1, (await worker.RunOnceAsync(token)).Delivery.Published);
        Assert.All(fixture.Probe.Invocations, item =>
        {
            Assert.Equal(id, item.Context.JobId);
            Assert.True(item.Stamp.Disposed);
        });
        Assert.Equal(new[] { 1, 2, 1 }, fixture.Probe.Invocations.Select(item => item.Context.Attempt));
    }

    [Fact]
    public async Task Handler_CanCommitItsOwnBusinessUnitAndFallbackRemainsAvailable()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new();
        await fixture.InitializeAsync<JobContext>(token);
        Guid id;
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            id = scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>()
                .Schedule<StoreOrderJob, TextArguments>(new("request"));
            db.EnqueueOutbox(new TestEvent());
            await db.SaveChangesAsync(token);
        }

        Assert.Equal(2, (await fixture.Services.GetRequiredService<IJobWorker<JobContext>>().RunOnceAsync(token)).Delivery.Published);
        Assert.Equal("example.event.v1", Assert.Single(fixture.Fallback.Events).EventType);
        await using AsyncServiceScope inspect = fixture.CreateScope();
        Assert.Equal(id.ToString(), (await inspect.ServiceProvider.GetRequiredService<JobContext>().Orders.SingleAsync(token)).Name);
    }

    [Fact]
    public async Task Routing_UnknownJobAndMalformedArgumentsNeverExecuteOrFallback()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(outbox: new() { MaximumAttempts = 1 });
        await fixture.InitializeAsync<JobContext>(token);
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            DateTime now = DateTime.UtcNow;
            db.EnqueueOutbox(new RawJob(Guid.NewGuid(), "craft.jobs:unknown.v1", now, JsonSerializer.SerializeToElement<object?>(null)));
            db.EnqueueOutbox(new RawJob(Guid.NewGuid(), "craft.jobs:text.v1", now, JsonSerializer.SerializeToElement<object?>(null)));
            db.EnqueueOutbox(new RawJob(Guid.NewGuid(), "craft.jobs:signal.v1", now, JsonSerializer.SerializeToElement("not null")));
            db.EnqueueOutbox(new CorruptJob());
            await db.SaveChangesAsync(token);
        }

        Assert.Equal(4, (await fixture.Services.GetRequiredService<IJobWorker<JobContext>>().RunOnceAsync(token)).Delivery.DeadLettered);
        Assert.Empty(fixture.Probe.Invocations);
        Assert.Empty(fixture.Fallback.Events);
    }

    [Fact]
    public async Task Routing_NoFallbackDoesNotSilentlyAcknowledgeOrdinaryEvents()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(fallback: false, outbox: new() { MaximumAttempts = 1 });
        await fixture.InitializeAsync<JobContext>(token);
        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            JobContext db = scope.ServiceProvider.GetRequiredService<JobContext>();
            db.EnqueueOutbox(new TestEvent());
            await db.SaveChangesAsync(token);
        }

        Assert.Equal(1, (await fixture.Services.GetRequiredService<IJobWorker<JobContext>>().RunOnceAsync(token)).Delivery.DeadLettered);
        Assert.Empty(fixture.Fallback.Events);
    }

    [Fact]
    public async Task Schedule_UnregisteredAndInvalidArgumentsRejectedWithoutStaging()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new();
        await fixture.InitializeAsync<JobContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        IJobScheduler<JobContext> scheduler = scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>();

        Assert.Throws<InvalidOperationException>(() => scheduler.Schedule<UnregisteredJob>());
        Assert.Throws<ArgumentNullException>(() => scheduler.Schedule<TextJob, TextArguments>(null!));
        Assert.Throws<ArgumentException>(() => scheduler.Schedule<TextJob, TextArguments>(new(new string('x', 100_000))));
        Assert.Throws<ArgumentException>(() => scheduler.Schedule<SignalJob>(jobId: Guid.Empty));
        Assert.False(scope.ServiceProvider.GetRequiredService<JobContext>().ChangeTracker.HasChanges());
    }
}
