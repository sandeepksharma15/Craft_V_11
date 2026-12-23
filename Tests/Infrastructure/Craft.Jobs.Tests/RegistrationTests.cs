using Craft.Data;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Craft.Jobs.Tests;

public sealed class RegistrationTests
{
    [Fact]
    public void Registration_RequiresExplicitUniqueStableJobNamesAndSingleDispatcher()
    {
        ServiceCollection services = new();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobs<JobContext>(_ => { }));
        Assert.Throws<ArgumentException>(() => services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>(" ")));
        Assert.Throws<ArgumentException>(() => services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("invalid/name")));
        Assert.Throws<ArgumentException>(() => services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>(new string('a', 129))));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobs<JobContext>(jobs => jobs
            .Add<SignalJob>("signal.v1").Add<SignalJob>("other.v1")));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobs<JobContext>(jobs => jobs
            .Add<SignalJob>("same.v1").Add<TextJob, TextArguments>("same.v1")));
        Assert.Throws<ArgumentNullException>(() => services.AddCraftJobs<JobContext>(null!));

        services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1"));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1")));

        ServiceCollection separateOutbox = new();
        separateOutbox.AddCraftOutbox<JobContext, FallbackPublisher>();
        Assert.Throws<InvalidOperationException>(() => separateOutbox.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1")));
    }

    [Fact]
    public void Worker_RequiresMatchingRegistrationAndValidBounds()
    {
        ServiceCollection services = new();
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobWorker<JobContext>());

        services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1"));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftJobWorker<JobContext>(new() { PollingInterval = TimeSpan.Zero }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftJobWorker<JobContext>(new() { PollingInterval = TimeSpan.FromHours(2) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftJobWorker<JobContext>(new() { MaximumTenantsPerPoll = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => services.AddCraftJobWorker<JobContext>(new() { MaximumTenantsPerPoll = 1001 }));
        Assert.Throws<InvalidOperationException>(() => services.AddCraftTenantJobWorker<JobContext, long, TenantDirectory>());
        services.AddCraftJobWorker<JobContext>(runHosted: false);
        Assert.Throws<InvalidOperationException>(() => services.AddCraftJobWorker<JobContext>());
        Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public async Task DefaultTenantRegistrationAndGlobalMisconfigurationFailClosed()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync(token);
        ServiceCollection services = new();
        services.AddLogging();
        services.AddCraftMultiTenant<KeyType>();
        services.AddCraftDbContext<JobContext>(options => options.UseSqlite(connection),
            features => features.UseMultiTenancy().UseTenantOutbox());
        services.AddCraftJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1"));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<JobContext>().Database.EnsureCreatedAsync(token);
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>()
            .Schedule<SignalJob>());

        ServiceCollection tenant = new();
        tenant.AddCraftTenantJobs<JobContext>(jobs => jobs.Add<SignalJob>("signal.v1"));
        tenant.AddCraftTenantJobWorker<JobContext, TenantDirectory>(runHosted: false);
        Assert.Contains(tenant, descriptor => descriptor.ServiceType == typeof(IJobWorker<JobContext>));
    }

    [Fact]
    public async Task HostedWorker_StartsPollingAfterHostStartsAndStops()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using JobFixture fixture = new(hosted: true, worker: new() { PollingInterval = TimeSpan.FromSeconds(1) });
        await fixture.InitializeAsync<JobContext>(token);
        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Probe.Execute = (_, _) =>
        {
            completed.TrySetResult();
            return Task.CompletedTask;
        };

        await using (AsyncServiceScope scope = fixture.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IJobScheduler<JobContext>>().Schedule<SignalJob>();
            await scope.ServiceProvider.GetRequiredService<JobContext>().SaveChangesAsync(token);
        }

        IHostedService hosted = Assert.Single(fixture.Services.GetServices<IHostedService>());
        await hosted.StartAsync(token);
        try
        {
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            Assert.Single(fixture.Probe.Invocations);
        }
        finally
        {
            await hosted.StopAsync(token);
        }
    }

    [Fact]
    public async Task HostedWorker_ContinuesAfterPollFailureAndReportsUnavailablePartitions()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        RecoveryWorker worker = new();
        await using JobFixture fixture = new(hosted: true, worker: new() { PollingInterval = TimeSpan.FromSeconds(1) },
            customize: services => services.AddSingleton<IJobWorker<JobContext>>(worker));
        IHostedService hosted = Assert.Single(fixture.Services.GetServices<IHostedService>());
        await hosted.StartAsync(token);
        try
        {
            await worker.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        }
        finally
        {
            await hosted.StopAsync(token);
        }
    }

    private sealed class RecoveryWorker : IJobWorker<JobContext>
    {
        private int _calls;
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<JobPollResult> RunOnceAsync(CancellationToken cancellationToken = default)
        {
            int call = Interlocked.Increment(ref _calls);
            if (call == 1)
                throw new InvalidOperationException("Temporary failure.");
            if (call == 3)
                Completed.TrySetResult();
            return Task.FromResult(new JobPollResult(0, 1, 1, new OutboxDispatchResult(0, 0, 0, 0)));
        }
    }
}
