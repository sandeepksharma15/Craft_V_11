using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Outbox.Tests;

public sealed class DispatchTests
{
    [Fact]
    public async Task Save_CommitsBusinessDataAndStableMessage_DispatchesOnce()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        OrderPlaced placed = new("record player");

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.Add(new Order { Name = placed.Name });
            db.EnqueueOutbox(placed);
            await db.SaveChangesAsync(token);

            Assert.Empty(fixture.Publisher.Messages);
        }

        await using AsyncServiceScope worker = fixture.CreateScope();
        IOutboxDispatcher<OrdersContext> dispatcher = worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        Assert.Equal(new OutboxDispatchResult(1, 0, 0, 0), await dispatcher.DispatchAsync(token));
        OutboxMessage message = Assert.Single(fixture.Publisher.Messages);
        Assert.Equal(placed.EventId, message.EventId);
        Assert.Equal(placed.EventType, message.EventType);
        Assert.Equal(placed.OccurredOnUtc, message.OccurredOnUtc);
        Assert.Equal(DateTimeKind.Utc, message.OccurredOnUtc.Kind);
        using JsonDocument payload = JsonDocument.Parse(message.Payload);
        Assert.Equal(placed.Name, payload.RootElement.GetProperty("Name").GetString());
        Assert.Equal(new OutboxDispatchResult(0, 0, 0, 0), await dispatcher.DispatchAsync(token));

        OrdersContext committed = worker.ServiceProvider.GetRequiredService<OrdersContext>();
        Assert.Equal(1, await committed.Orders.CountAsync(token));
    }

    [Fact]
    public async Task Enqueue_DelayedMessageBecomesEligibleAtUtcBoundary()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        db.EnqueueOutbox(new OrderPlaced("delayed"), fixture.Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5)).AddSeconds(3));
        await db.SaveChangesAsync(token);

        IOutboxDispatcher<OrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        Assert.Equal(0, (await dispatcher.DispatchAsync(token)).Published);
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, (await dispatcher.DispatchAsync(token)).Published);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Published);
        Assert.Equal(1, Assert.Single(fixture.Publisher.Messages).Attempt);
    }

    [Fact]
    public async Task Save_OuterRollbackAndBusinessFailure_NeverDeliver()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(token);
            db.Add(new Order { Name = "rolled back" });
            db.EnqueueOutbox(new OrderPlaced("rolled back"));
            await db.SaveChangesAsync(token);

            IOutboxDispatcher<OrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(token));
            await transaction.RollbackAsync(token);
        }

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.Add(new Order { Name = "duplicate" });
            db.Add(new Order { Name = "duplicate" });
            db.EnqueueOutbox(new OrderPlaced("duplicate"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        await using AsyncServiceScope worker = fixture.CreateScope();
        IOutboxDispatcher<OrdersContext> dispatch = worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        Assert.Equal(new OutboxDispatchResult(0, 0, 0, 0), await dispatch.DispatchAsync(token));
        Assert.Empty(fixture.Publisher.Messages);
        Assert.Empty(await worker.ServiceProvider.GetRequiredService<OrdersContext>().Orders.ToListAsync(token));
    }

    [Fact]
    public async Task Save_DuplicateMessageId_RollsBackBusinessWrite()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new();
        await fixture.InitializeAsync<OrdersContext>(token);
        OrderPlaced message = new("original");

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.EnqueueOutbox(message);
            db.SaveChanges();
        }

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
            db.Add(new Order { Name = "must not commit" });
            db.EnqueueOutbox(message);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        }

        await using AsyncServiceScope worker = fixture.CreateScope();
        Assert.Empty(await worker.ServiceProvider.GetRequiredService<OrdersContext>().Orders.ToListAsync(token));
        Assert.Equal(1, (await worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>().DispatchAsync(token)).Published);
    }

    [Fact]
    public async Task Dispatch_FailuresBackOffThenDeadLetterAndExplicitRequeue()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        OutboxOptions options = new() { MaximumAttempts = 3, InitialRetryDelay = TimeSpan.FromSeconds(2),
            MaximumRetryDelay = TimeSpan.FromSeconds(3) };
        await using OutboxFixture fixture = new(options: options);
        await fixture.InitializeAsync<OrdersContext>(token);
        OrderPlaced placed = new("retry");
        fixture.Publisher.Deliver = (_, _) => throw new InvalidOperationException("private");

        await using AsyncServiceScope worker = fixture.CreateScope();
        OrdersContext db = worker.ServiceProvider.GetRequiredService<OrdersContext>();
        db.EnqueueOutbox(placed);
        await db.SaveChangesAsync(token);

        IOutboxDispatcher<OrdersContext> dispatcher = worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Retried);
        Assert.Equal(0, (await dispatcher.DispatchAsync(token)).Retried);
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Retried);
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(0, (await dispatcher.DispatchAsync(token)).DeadLettered);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).DeadLettered);
        OutboxDeadLetter dead = Assert.Single(await dispatcher.GetDeadLettersAsync(token));
        Assert.Equal(placed.EventId, dead.EventId);
        Assert.Equal(3, dead.Attempts);

        Assert.False(await dispatcher.RequeueDeadLetterAsync(Guid.NewGuid(), token));
        fixture.Publisher.Deliver = null;
        Assert.True(await dispatcher.RequeueDeadLetterAsync(dead.EventId, token));
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Published);
        Assert.Empty(await dispatcher.GetDeadLettersAsync(token));
        Assert.All(fixture.Publisher.Messages, message => Assert.Equal(placed.EventId, message.EventId));
        Assert.Equal(new[] { 1, 2, 3, 1 }, fixture.Publisher.Messages.Select(message => message.Attempt));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Dispatch_CancelledClaimIsRecoveredAfterLeaseOrDeadLettered(int attempts)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        OutboxOptions options = new() { MaximumAttempts = attempts, LeaseDuration = TimeSpan.FromSeconds(2) };
        await using OutboxFixture fixture = new(options: options);
        await fixture.InitializeAsync<OrdersContext>(token);

        await using AsyncServiceScope scope = fixture.CreateScope();
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        db.EnqueueOutbox(new OrderPlaced("crash"));
        await db.SaveChangesAsync(token);
        using CancellationTokenSource cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        fixture.Publisher.Deliver = (_, _) =>
        {
            cancelled.Cancel();
            throw new OperationCanceledException(cancelled.Token);
        };

        IOutboxDispatcher<OrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.DispatchAsync(cancelled.Token));
        fixture.Publisher.Deliver = null;
        Assert.Equal(new OutboxDispatchResult(0, 0, 0, 0), await dispatcher.DispatchAsync(token));

        fixture.Clock.Advance(TimeSpan.FromSeconds(2));
        OutboxDispatchResult recovered = await dispatcher.DispatchAsync(token);
        Assert.Equal(attempts == 1 ? 1 : 0, recovered.DeadLettered);
        Assert.Equal(attempts == 2 ? 1 : 0, recovered.Published);
    }

    [Fact]
    public async Task Dispatch_ExpiredLeaseIsReclaimed_OldOwnerCannotAcknowledge()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        OutboxOptions options = new() { LeaseDuration = TimeSpan.FromSeconds(2) };
        await using OutboxFixture fixture = new(options: options);
        await fixture.InitializeAsync<OrdersContext>(token);
        await using AsyncServiceScope first = fixture.CreateScope();
        await using AsyncServiceScope second = fixture.CreateScope();
        OrdersContext db = first.ServiceProvider.GetRequiredService<OrdersContext>();
        db.EnqueueOutbox(new OrderPlaced("race"));
        await db.SaveChangesAsync(token);

        IOutboxDispatcher<OrdersContext> worker1 = first.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        IOutboxDispatcher<OrdersContext> worker2 = second.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        fixture.Publisher.Deliver = async (_, _) =>
        {
            Assert.Equal(0, (await worker2.DispatchAsync(token)).Published);
            fixture.Clock.Advance(TimeSpan.FromSeconds(2));
            fixture.Publisher.Deliver = null;
            Assert.Equal(1, (await worker2.DispatchAsync(token)).Published);
        };

        Assert.Equal(new OutboxDispatchResult(0, 0, 0, 1), await worker1.DispatchAsync(token));
        Assert.Equal(2, fixture.Publisher.Messages.Count);
        Assert.Single(fixture.Publisher.Messages.Select(message => message.EventId).Distinct());
    }

    [Fact]
    public async Task Purge_RemovesOnlyOneBoundedPublishedBatch()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using OutboxFixture fixture = new(options: new() { BatchSize = 1 });
        await fixture.InitializeAsync<OrdersContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        OrdersContext db = scope.ServiceProvider.GetRequiredService<OrdersContext>();
        db.EnqueueOutbox(new OrderPlaced("first"));
        db.EnqueueOutbox(new OrderPlaced("second"));
        db.EnqueueOutbox(new OrderPlaced("third"));
        await db.SaveChangesAsync(token);

        IOutboxDispatcher<OrdersContext> dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<OrdersContext>>();
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Published);
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Published);
        DateTime cutoff = fixture.Clock.GetUtcNow().UtcDateTime.AddSeconds(1);
        Assert.Equal(1, await dispatcher.PurgePublishedAsync(cutoff, token));
        Assert.Equal(1, await dispatcher.PurgePublishedAsync(cutoff, token));
        Assert.Equal(0, await dispatcher.PurgePublishedAsync(cutoff, token));
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).Published);
        await Assert.ThrowsAsync<ArgumentException>(() => dispatcher.PurgePublishedAsync(DateTime.Now, token));
    }
}
