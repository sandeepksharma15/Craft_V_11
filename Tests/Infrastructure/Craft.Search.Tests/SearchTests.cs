using Craft.Data;
using Craft.Documents.Storage;
using Craft.Files;
using Craft.Jobs;
using Craft.Outbox;
using Craft.Search.Documents;
using Craft.Search.Jobs;
using Craft.Search.PostgreSQL;
using Craft.Workflow;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Craft.Search.Tests;

public sealed class SearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static SearchAccess Access(string scope) => new(scope, ["read"], (_, _, _) => ValueTask.FromResult(true));

    [Fact]
    public Task MemoryProvider() => CheckProviderAsync(new MemorySearchIndex(), "west");

    [Fact]
    public async Task PostgreSqlProvider()
    {
        string? connection = Environment.GetEnvironmentVariable("CRAFT_SEARCH_POSTGRESQL");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set CRAFT_SEARCH_POSTGRESQL to a disposable database.");
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(connection!);
        var index = new PostgreSqlSearchIndex(source);
        await index.InitializeAsync(Token);
        await index.InitializeAsync(Token);
        string scope = Guid.NewGuid().ToString("N");
        await CheckProviderAsync(index, scope);

        SearchAccess access = Access(scope);
        await index.ApplyAsync(new(new(scope, "asset", "a"), 1, new("Scanner", "east wing service", "read")), Token);
        await index.ApplyAsync(new(new(scope, "asset", "b"), 1, new("Counter", "east service wing", "read")), Token);
        Assert.Equal("Scanner", Assert.Single(await index.SearchAsync(access, new("scaner"), Token)).Title);
        Assert.Equal("Scanner", Assert.Single(await index.SearchAsync(access, new("\"east wing\""), Token)).Title);
        Assert.Equal("Counter", Assert.Single(await index.SearchAsync(access, new("east -scanner"), Token)).Title);
        Assert.Equal(2, (await index.SearchAsync(access, new("scanner OR counter"), Token)).Count);
    }

    private static async Task CheckProviderAsync(ISearchIndex index, string scope)
    {
        SearchAccess access = Access(scope);
        SearchKey key = new(scope, "policy", "1");
        SearchChange first = new(key, 1, new("Travel policy", "expenses", "read"));
        await index.ApplyAsync(first, Token);
        await index.ApplyAsync(new(new(scope, "page", "2"), 1, new("Help", "Travel policy", "read")), Token);
        await index.ApplyAsync(new(new(scope, "policy", "3"), 1, new("Travel secrets", "", "private")), Token);
        await index.ApplyAsync(new(first.Key with { Scope = scope + "x" }, 1, first.Content), Token);
        IReadOnlyList<SearchHit> hits = await index.SearchAsync(access, new("travel"), Token);
        Assert.Equal(["Travel policy", "Help"], hits.Select(h => h.Title));
        Assert.Equal(key, Assert.Single(await index.SearchAsync(access, new("tra", Suggest: true), Token)).Key);
        Assert.Equal(key, Assert.Single(await index.SearchAsync(access, new("travel", "policy"), Token)).Key);
        SearchAccess revoked = access with { CanReadAsync = (k, _, _) => ValueTask.FromResult(k != key) };
        Assert.Empty(await index.SearchAsync(revoked, new("tra", Suggest: true), Token));
        Assert.Equal("Help", Assert.Single(await index.SearchAsync(revoked, new("travel", Limit: 1), Token)).Title);
        await index.ApplyAsync(new(key, 3, null), Token);
        await index.ApplyAsync(first with { Revision = 2 }, Token);
        await index.ApplyAsync(first with { Revision = 3 }, Token);
        Assert.Empty(await index.SearchAsync(access, new("travel", "policy"), Token));
        Assert.Empty(await index.SearchAsync(access, new("' ; --"), Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => index.SearchAsync(access, new("ok", Limit: 51), Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => index.SearchAsync(access, new("travel"), new(true)));
    }

    [Fact]
    public async Task WorkerSynchronizesOnlyCommittedKeys()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(Token);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISearchIndex, MemorySearchIndex>();
        services.AddScoped<ISearchSource, Source>();
        services.AddCraftDbContext<JobDb>(options => options.UseSqlite(connection), features => features.UseOutbox());
        services.AddCraftJobs<JobDb>(jobs => jobs.AddSearchSync());
        services.AddCraftJobWorker<JobDb>(runHosted: false);
        await using ServiceProvider provider = services.BuildServiceProvider();
        IJobWorker<JobDb> worker = provider.GetRequiredService<IJobWorker<JobDb>>();
        ISearchIndex index = provider.GetRequiredService<ISearchIndex>();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        JobDb db = scope.ServiceProvider.GetRequiredService<JobDb>();
        await db.Database.EnsureCreatedAsync(Token);
        IJobScheduler<JobDb> scheduler = scope.ServiceProvider.GetRequiredService<IJobScheduler<JobDb>>();
        scheduler.ScheduleSearchSync(new("west", "order", "1"));
        Assert.Equal(0, (await worker.RunOnceAsync(Token)).Delivery.Published);
        await db.SaveChangesAsync(Token);
        Assert.Equal(1, (await worker.RunOnceAsync(Token)).Delivery.Published);
        Assert.Single(await index.SearchAsync(Access("west"), new("service"), Token));
    }

    [Fact]
    public async Task ApprovedDocumentIsSearchableUntilPurge()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            await using var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(Token);
            var services = new ServiceCollection();
            services.AddDbContextFactory<DocsDb>(o => o.UseSqlite(connection));
            services.AddCraftLocalFiles(root, options => options.UploadTypes["documents"] = new() { AllowedExtensions = [".txt"] });
            await using ServiceProvider provider = services.BuildServiceProvider();
            IDbContextFactory<DocsDb> factory = provider.GetRequiredService<IDbContextFactory<DocsDb>>();
            await using DocsDb db = await factory.CreateDbContextAsync(Token);
            await db.Database.EnsureCreatedAsync(Token);
            var store = new DocumentStore<DocsDb>(factory, provider.GetRequiredService<IFileService>(),
                new(TimeSpan.FromTicks(1)), TimeProvider.System);
            WorkflowActor owner = new("west", "Sam", _ => true);
            WorkflowActor reviewer = new("west", "Jo", _ => true);
            using MemoryStream stream = new(System.Text.Encoding.UTF8.GetBytes(new string(' ', 5000) + "refunds"));
            DocumentInfo draft = await store.SubmitAsync(owner, reviewer, "Travel", "HR", stream, "travel.txt", token: Token);
            var index = new MemorySearchIndex();
            SearchAccess access = Access("west") with { Permissions = ["documents.read"] };
            SearchChange pending = await DocumentSearch.LoadAsync(store, owner, draft.Id, 1, 1, Token);
            Assert.Null(pending.Content);
            await store.DecideAsync(reviewer, draft.Id, 1, 1, true, token: Token);
            SearchChange approved = await DocumentSearch.LoadAsync(store, owner, draft.Id, 1, 2, Token);
            await index.ApplyAsync(approved, Token);
            Assert.Single(await index.SearchAsync(access, new("refunds"), Token));
            await store.PurgeAsync(owner, draft.Id, 1, 2, Token);
            await index.ApplyAsync(await DocumentSearch.LoadAsync(store, owner, draft.Id, 1, 3, Token), Token);
            Assert.Empty(await index.SearchAsync(access, new("refunds"), Token));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class DocsDb(DbContextOptions<DocsDb> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.ConfigureDocuments();
    }

    private sealed class JobDb(DbContextOptions<JobDb> options) : CraftDbContext(options);

    private sealed class Source : ISearchSource
    {
        public Task<SearchChange> LoadAsync(SearchKey key, CancellationToken token)
            => Task.FromResult(new SearchChange(key, 1, new("Service ticket", "", "read")));
    }
}
