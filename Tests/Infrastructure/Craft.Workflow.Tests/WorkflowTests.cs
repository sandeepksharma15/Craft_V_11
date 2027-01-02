using Craft.Data;
using Craft.Jobs;
using Craft.Notifications;
using Craft.Outbox;
using Craft.Workflow.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Workflow.Tests;

public sealed class WorkflowTests
{
    #region Fields

    private static readonly WorkflowDefinition Policy = new("expense", 1, "Team", "submit",
        [new("Team", "review", TimeSpan.FromHours(1), "delegate"), new("Finance", "pay"),
         new("Accepted"), new("Rejected")],
        [new("Team", "Approve", "Finance"), new("Finance", "Approve", "Accepted"),
         new("Team", "Reject", "Rejected", true)]);

    private static readonly WorkflowActor Owner = new("a", "owner", _ => true);
    private static readonly WorkflowActor Lead = new("a", "lead", _ => true);
    private static readonly WorkflowActor Deputy = new("a", "deputy", _ => true);
    private static readonly WorkflowActor Finance = new("a", "finance", p => p == "pay");
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    #endregion

    #region Methods

    [Fact]
    public void DefinitionRejectsAmbiguousAndUnfinishableFlows()
    {
        WorkflowState[] states = [new("a", "review"), new("b")];
        WorkflowTransition route = new("a", "approve", "b");
        Assert.Throws<ArgumentException>(() => new WorkflowDefinition("x", 1, "a", "submit", states, [route, route]));
        Assert.Throws<ArgumentException>(() => new WorkflowDefinition("x", 1, "a", "submit", states, [route with { To = "a" }]));
        Assert.Throws<ArgumentException>(() => new WorkflowDefinition("x", 1, "a", "submit", states, [route with { To = "unknown" }]));
    }

    [Fact]
    public void DecisionsRequireCurrentScopedPermissionAndDistinctReviewers()
    {
        Assert.Throws<UnauthorizedAccessException>(() => WorkflowInstance.Start(Policy, Finance, Lead, Now));
        Assert.Throws<UnauthorizedAccessException>(() => WorkflowInstance.Start(Policy, Owner, Owner, Now));
        WorkflowInstance request = WorkflowInstance.Start(Policy, Owner, Lead, Now);
        foreach (WorkflowActor actor in new[] { Deputy, Lead with { Scope = "b" }, Lead with { Can = _ => false } })
            Assert.Throws<UnauthorizedAccessException>(() => request.Decide(actor, "Approve", Now, Finance));

        foreach (WorkflowActor target in new[] { Lead, Owner, Finance with { Scope = "b" } })
            Assert.Throws<UnauthorizedAccessException>(() => request.Decide(Lead, "Approve", Now, target));

        Assert.Throws<ArgumentException>(() => request.Decide(Lead, "Reject", Now, reason: " "));
        Assert.Throws<InvalidOperationException>(() => request.Decide(Lead, "Pay", Now));
        WorkflowInstance approved = request.Decide(Lead, "Approve", Now, Finance).Decide(Finance, "Approve", Now);
        Assert.True(approved.Completed);
        Assert.Equal("Accepted", approved.Current.State);
        Assert.Single(request.History);
        Assert.Throws<UnauthorizedAccessException>(() => approved.Decide(Finance, "Approve", Now));
        Assert.Throws<InvalidOperationException>(() => WorkflowInstance.Restore(Policy, approved.History.Skip(1)));
    }

    [Fact]
    public void DelegationPreservesDeadlineAndTransfersAuthority()
    {
        WorkflowInstance request = WorkflowInstance.Start(Policy, Owner, Lead, Now);
        Assert.Throws<InvalidOperationException>(() => request.Escalate(Deputy, Now));
        Assert.Throws<UnauthorizedAccessException>(() => request.Delegate(Lead, Finance, Now, "Leave"));
        Assert.Throws<UnauthorizedAccessException>(() => request.Delegate(Lead with { Can = p => p == "review" }, Deputy, Now, "Leave"));
        WorkflowInstance delegated = request.Delegate(Lead, Deputy, Now.AddMinutes(30), "Leave");
        Assert.Equal(Now.AddHours(1), delegated.Current.Due);
        Assert.Throws<UnauthorizedAccessException>(() => delegated.Decide(Lead, "Reject", Now.AddHours(1), reason: "Duplicate"));
        WorkflowInstance rejected = delegated.Decide(Deputy, "Reject", Now.AddHours(1), reason: "Duplicate");
        Assert.Equal("Duplicate", rejected.Current.Reason);
        Assert.Null(rejected.Current.Due);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CommittedDeadlineRechecksRevisionAndQueuesOnlyCommittedNotifications(bool decided)
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(token);
        await VerifyStoreAsync(options => options.UseSqlite(connection), decided, false, token);
    }

    [Fact]
    public async Task PostgreSqlRoundTripPreservesDecisionsAndRejectsCompetingWriters()
    {
        string? source = Environment.GetEnvironmentVariable("CRAFT_WORKFLOW_POSTGRESQL");
        if (string.IsNullOrWhiteSpace(source))
            return;

        var settings = new Npgsql.NpgsqlConnectionStringBuilder(source)
        {
            Database = $"workflow_{Guid.NewGuid():N}",
            Pooling = false
        };
        await VerifyStoreAsync(options => options.UseNpgsql(settings.ConnectionString), true, true,
            TestContext.Current.CancellationToken);
    }

    private static async Task VerifyStoreAsync(Action<DbContextOptionsBuilder> configure,
        bool decided, bool temporaryDatabase, CancellationToken token)
    {
        var clock = new Clock { Now = DateTimeOffset.UtcNow.AddSeconds(-1) };
        clock.Now = clock.Now.AddTicks(7 - clock.Now.Ticks % 10);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<IWorkflowDirectory>(clock);
        services.AddScoped<WorkflowStore<StoreDb>>();
        services.AddCraftDbContext<StoreDb>(configure, features => features.UseOutbox());
        services.AddCraftJobs<StoreDb>(jobs => jobs.AddWorkflowDeadlines().AddNotificationDelivery<StoreDb, string>());
        services.AddCraftJobWorker<StoreDb>(runHosted: false);
        services.AddCraftNotifications<string>(channels => channels.Add<Capture>(NotificationChannel.InApp));
        services.AddCraftNotificationQueue<StoreDb, string>();
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        WorkflowInstance request = WorkflowInstance.Start(Policy, Owner, Lead, clock.Now);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        StoreDb db = scope.ServiceProvider.GetRequiredService<StoreDb>();
        try
        {
            await db.Database.EnsureCreatedAsync(token);
            WorkflowStore<StoreDb> store = scope.ServiceProvider.GetRequiredService<WorkflowStore<StoreDb>>();
            await store.StageAsync(request, token);
            await db.SaveChangesAsync(token);
            Assert.Null(await store.LoadAsync("other", request.Current.Id, token));
            Assert.Null(await store.LoadAsync("a", Guid.NewGuid(), token));
            Assert.Equal(0, clock.Resolutions);
            WorkflowInstance altered = WorkflowInstance.Restore(Policy, [request.Current with { Actor = "other" }]);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                store.StageAsync(altered.Decide(Lead, "Approve", clock.Now, Finance), token));
            IJobWorker<StoreDb> worker = provider.GetRequiredService<IJobWorker<StoreDb>>();
            await worker.RunOnceAsync(token);
            Assert.Equal(["lead"], clock.Recipients);
            Assert.Equal(0, clock.Lookups);
            if (decided)
            {
                await using AsyncServiceScope concurrent = provider.CreateAsyncScope();
                WorkflowStore<StoreDb> competing = concurrent.ServiceProvider.GetRequiredService<WorkflowStore<StoreDb>>();
                await competing.StageAsync(request.Decide(Lead, "Approve", clock.Now, Finance), token);
                await store.StageAsync(request.Decide(Lead, "Reject", clock.Now, reason: "Duplicate"), token);
                await db.SaveChangesAsync(token);
                StoreDb losingContext = concurrent.ServiceProvider.GetRequiredService<StoreDb>();
                await Assert.ThrowsAsync<DbUpdateException>(() => losingContext.SaveChangesAsync(token));
            }

            clock.Now = clock.Now.AddHours(1);
            await worker.RunOnceAsync(token);
            await worker.RunOnceAsync(token);
            WorkflowInstance? latest = await store.LoadAsync("a", request.Current.Id, token);
            Assert.NotNull(latest);
            Assert.Equal(2, latest.Current.Revision);
            Assert.Equal(decided ? WorkflowEvent.Decision : WorkflowEvent.Escalation, latest.Current.Kind);
            Assert.Equal(decided ? 0 : 1, clock.Lookups);
            Assert.Equal(["lead", decided ? "owner" : "deputy"], clock.Recipients);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                store.StageAsync(request.Decide(Lead, "Approve", clock.Now, Finance), token));
        }
        finally
        {
            if (temporaryDatabase)
                await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    #endregion

    private sealed class StoreDb(DbContextOptions<StoreDb> options) : CraftDbContext(options)
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ConfigureWorkflow();
    }

    private sealed class Clock : TimeProvider, IWorkflowDirectory
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public List<string> Recipients { get; } = [];
        public int Lookups { get; private set; }
        public override DateTimeOffset GetUtcNow() => Now;
        public int Resolutions { get; private set; }

        public WorkflowDefinition Resolve(string name, int version)
        {
            Resolutions++;
            return Policy;
        }

        public Task<WorkflowActor> ResolveEscalationAsync(WorkflowInstance instance, CancellationToken token)
        {
            Lookups++;
            return Task.FromResult(Deputy);
        }
    }

    private sealed class Capture(TimeProvider clock) : INotificationChannel<string>
    {
        public Task DeliverAsync(NotificationDelivery<string> delivery, CancellationToken cancellationToken = default)
        {
            ((Clock)clock).Recipients.Add(delivery.Request.RecipientId);
            return Task.CompletedTask;
        }
    }
}
