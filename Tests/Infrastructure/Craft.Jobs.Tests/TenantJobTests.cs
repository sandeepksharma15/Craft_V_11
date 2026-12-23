using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs.Tests;

public sealed class TenantJobTests
{
    [Fact]
    public async Task Worker_ProcessesAuthorizedDistinctTenantsAndReestablishesFreshHandlerScopes()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(tenant: true);
        await fixture.InitializeAsync<TenantJobContext>(token);
        fixture.Directory.Identifiers = ["main", "main", "other", "inactive", "missing"];

        await using (AsyncServiceScope scope = fixture.CreateScope(1))
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>()
                .Schedule<TextJob, TextArguments>(new("main job"));
            await scope.ServiceProvider.GetRequiredService<TenantJobContext>().SaveChangesAsync(token);
        }

        await using (AsyncServiceScope scope = fixture.CreateScope(2, "other"))
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>()
                .Schedule<TextJob, TextArguments>(new("other job"));
            await scope.ServiceProvider.GetRequiredService<TenantJobContext>().SaveChangesAsync(token);
        }

        IJobWorker<TenantJobContext> worker = fixture.Services.GetRequiredService<IJobWorker<TenantJobContext>>();
        JobPollResult result = await worker.RunOnceAsync(token);
        Assert.Equal(new JobPollResult(2, 2, 0, new OutboxDispatchResult(2, 0, 0, 0)), result);
        Assert.Contains(fixture.Probe.Invocations, item => item.Tenant == 1 && item.Text == "main job");
        Assert.Contains(fixture.Probe.Invocations, item => item.Tenant == 2 && item.Text == "other job");
        Assert.All(fixture.Probe.Invocations, item => Assert.True(item.Stamp.Disposed));
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Publisher_RejectsDeactivatedOrReassignedTenantEvenWithExistingScope(bool reassigned)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(tenant: true, outbox: new() { MaximumAttempts = 1 });
        await fixture.InitializeAsync<TenantJobContext>(token);
        await using (AsyncServiceScope scope = fixture.CreateScope(1))
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>().Schedule<SignalJob>();
            await scope.ServiceProvider.GetRequiredService<TenantJobContext>().SaveChangesAsync(token);
        }

        await using AsyncServiceScope worker = fixture.CreateScope(1);
        fixture.Directory.Entries["main"] = reassigned ? new(99, "main") : new(1, "main", false);
        IOutboxDispatcher<TenantJobContext> dispatcher = worker.ServiceProvider.GetRequiredService<IOutboxDispatcher<TenantJobContext>>();
        Assert.Equal(1, (await dispatcher.DispatchAsync(token)).DeadLettered);
        Assert.Empty(fixture.Probe.Invocations);
    }

    [Fact]
    public async Task Worker_DoesNotDispatchUnauthorizedOrInvalidTenantPage()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(tenant: true, worker: new() { MaximumTenantsPerPoll = 2 });
        await fixture.InitializeAsync<TenantJobContext>(token);

        await using (AsyncServiceScope scope = fixture.CreateScope(1))
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>().Schedule<SignalJob>();
            await scope.ServiceProvider.GetRequiredService<TenantJobContext>().SaveChangesAsync(token);
        }

        IJobWorker<TenantJobContext> worker = fixture.Services.GetRequiredService<IJobWorker<TenantJobContext>>();
        fixture.Directory.Identifiers = ["other"];
        Assert.Equal(0, (await worker.RunOnceAsync(token)).Delivery.Published);
        fixture.Directory.Identifiers = ["main", "other", "inactive"];
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunOnceAsync(token));
        fixture.Directory.Identifiers = [" "];
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunOnceAsync(token));
        fixture.Directory.Identifiers = [new string('a', 257)];
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.RunOnceAsync(token));

        fixture.Directory.Identifiers = ["main"];
        fixture.Directory.Entries["main"] = new(1, "main", false);
        Assert.Equal(1, (await worker.RunOnceAsync(token)).SkippedPartitions);
        Assert.Empty(fixture.Probe.Invocations);
    }

    [Fact]
    public async Task Worker_IsolatesDirectoryFailureAndRejectsMismatchedIdentifier()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(tenant: true);
        await fixture.InitializeAsync<TenantJobContext>(token);
        fixture.Directory.Identifiers = ["main", "other", "inactive"];
        fixture.Directory.FailIdentifier = "main";
        fixture.Directory.Entries["inactive"] = new(3, "wrong");
        await using (AsyncServiceScope scope = fixture.CreateScope(2, "other"))
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>().Schedule<SignalJob>();
            await scope.ServiceProvider.GetRequiredService<TenantJobContext>().SaveChangesAsync(token);
        }

        IJobWorker<TenantJobContext> worker = fixture.Services.GetRequiredService<IJobWorker<TenantJobContext>>();
        Assert.Equal(new JobPollResult(1, 1, 1, new OutboxDispatchResult(1, 0, 0, 0)), await worker.RunOnceAsync(token));
        Assert.Equal(2, Assert.Single(fixture.Probe.Invocations).Tenant);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.RunOnceAsync(cancelled.Token));
    }

    [Fact]
    public async Task Schedule_MissingTenantFailsBeforeEnqueue()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(tenant: true);
        await fixture.InitializeAsync<TenantJobContext>(token);
        await using AsyncServiceScope scope = fixture.CreateScope();
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IJobScheduler<TenantJobContext>>()
            .Schedule<SignalJob>());
    }
}
