using System.Collections.Immutable;
using Craft.Search.Advanced;
using Craft.Jobs;
using Craft.Search.Jobs;
using Craft.Search.PostgreSQL;
using Npgsql;

namespace Craft.Search.Tests;

public sealed class AdvancedSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MemoryContracts()
    {
        await VerifySearchAsync(new MemorySearchIndex());
        await VerifyAlertsAsync(new MemorySavedSearchStore());
    }

    [Fact]
    public async Task PostgreSqlContracts()
    {
        string? connection = Environment.GetEnvironmentVariable("CRAFT_SEARCH_POSTGRESQL");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set CRAFT_SEARCH_POSTGRESQL to a disposable database.");
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(connection!);
        var index = new PostgreSqlSearchIndex(source);
        await index.InitializeVectorsAsync(Token);
        await using NpgsqlCommand setup = source.CreateCommand(PostgreSqlSavedSearchStore.SchemaSql);
        await setup.ExecuteNonQueryAsync(Token);
        await VerifySearchAsync(index);
        await VerifyAlertsAsync(new PostgreSqlSavedSearchStore(source));
    }

    private static async Task VerifySearchAsync(ISearchIndex index)
    {
        string scope = Guid.NewGuid().ToString("N");
        SearchAccess access = new(scope, ["read"], (key, _, _) => ValueTask.FromResult(key.Id != "revoked"));
        SearchDictionary dictionary = new SearchDictionary().Add("en", "bill", "invoice").Add("fr", "note", "facture");
        var engine = new AdvancedSearch(index, dictionary, new Model());
        SearchVector east = new("sample", [1, 0]);
        SearchVector north = new("sample", [0, 1]);
        async Task PutAsync(string id, string title, string team, SearchVector vector, string grant = "read")
        {
            SearchContent content = new(title, "", grant)
            {
                Vector = vector,
                Fields = ImmutableDictionary<string, string>.Empty.Add("team", team)
            };
            await index.ApplyAsync(new(new(scope, "item", id), 1, content), Token);
        }

        await PutAsync("a", "Invoice", "Accounts", east);
        await PutAsync("b", "Receipt", "Retail", east);
        await PutAsync("c", "Bill", "Sales", north);
        await PutAsync("revoked", "Bill", "Restricted", east);
        await PutAsync("private", "Bill", "Restricted", east, "admin");
        await PutAsync("other", "Different model", "Other", new("different", [1, 0]));
        await PutAsync("larger", "New dimension", "Other", new("sample", [1, 0, 0]));
        SearchPlan plan = new(new("bill"), "en-US");
        SearchPage lexical = await engine.RunAsync(access, plan, Token);
        Assert.Equal(["Bill", "Invoice"], lexical.Hits.Select(hit => hit.Title));
        Assert.Single((await engine.RunAsync(access, plan with { Language = "fr" }, Token)).Hits);
        SearchPage semantic = await engine.RunAsync(access, plan with { Mode = SearchMode.Semantic }, Token);
        Assert.Equal(["Invoice", "Receipt"], semantic.Hits.Select(hit => hit.Title));

        SearchPlan hybrid = plan with { Mode = SearchMode.Hybrid };
        SearchPage page = await engine.RunAsync(access, hybrid, Token);
        Assert.Equal("Invoice", page.Hits[0].Title);
        Assert.Equal(3, page.Facets.Count);
        Assert.DoesNotContain(page.Facets, facet => facet.Value == "Restricted");
        SearchQuery filter = new("bill") { Filters = ImmutableDictionary<string, string>.Empty.Add("team", "Retail") };
        Assert.Equal("Receipt", Assert.Single((await engine.RunAsync(access, hybrid with { Query = filter }, Token)).Hits).Title);
        await index.ApplyAsync(new(new(scope, "item", "b"), 2, null), Token);
        Assert.Empty((await engine.RunAsync(access, hybrid with { Query = filter }, Token)).Hits);
    }

    private static async Task VerifyAlertsAsync(ISavedSearchStore store)
    {
        var saved = new SavedSearches(store);
        SearchOwner owner = new(Guid.NewGuid().ToString("N"), "Jo");
        SearchHit hit = new(new(owner.Scope, "guide", "1"), 1, "Travel", 1);
        SearchPlan plan = new(new("travel") { Filters = ImmutableDictionary<string, string>.Empty.Add("type", "guide") });
        SavedSearch item = await saved.SaveAsync(owner, "Trips", plan, true, [hit], Token);
        Assert.Empty(await store.ListAsync(owner with { Subject = "Sam" }, Token));
        Assert.Empty(await store.ListAsync(owner with { Scope = "other" }, Token));
        Assert.Equal("guide", Assert.Single(await store.ListAsync(owner, Token)).Plan.Query.Filters["type"]);
        Task<IReadOnlyList<SearchHit>> CheckAsync() => saved.CheckAsync(owner, item.Id,
            (_, _) => Task.FromResult<IReadOnlyList<SearchHit>>([hit with { Revision = 2 }]), Token);
        Assert.Single((await Task.WhenAll(CheckAsync(), CheckAsync())).SelectMany(results => results));
        Assert.Empty(await CheckAsync());
        await store.DeleteAsync(owner, item.Id, Token);
        Assert.Empty(await store.ListAsync(owner, Token));
    }

    [Fact]
    public void SafeHighlightsAndLanguageRules()
    {
        SearchFragment[] fragments = SearchHighlight.Split("<script>Travel</script>", ["travel"]).ToArray();
        Assert.Equal("Travel", Assert.Single(fragments, fragment => fragment.Matched).Text);
        Assert.Equal("<script>Travel</script>", string.Concat(fragments.Select(fragment => fragment.Text)));
        SearchDictionary dictionary = new SearchDictionary().Add("fr", "voyage", "trajet");
        Assert.Contains("trajet", dictionary.Expand("voyage", "fr-CA"));
        Assert.Single(dictionary.Expand("\"voyage\"", "fr"));
        Assert.Single(dictionary.Expand("voyage OR train", "fr"));
        Assert.Throws<ArgumentException>(() => new SearchVector("m", [float.NaN]));
        Assert.Throws<ArgumentException>(() => new SearchVector("m", [0]));
    }

    [Fact]
    public void AnalyticsTrackOnlyAggregates()
    {
        var counters = new SearchAnalytics();
        counters.Record(0, TimeSpan.FromMilliseconds(5));
        counters.Record(2, TimeSpan.FromMilliseconds(15));
        counters.Selected();
        Assert.Equal(2, counters.Queries);
        Assert.Equal(1, counters.Empty);
        Assert.Equal(1, counters.Selections);
        Assert.Equal(10, counters.AverageMilliseconds);
    }

    [Fact]
    public async Task SavedOperatorQueriesRequireCompatibleSyntax()
    {
        var engine = new AdvancedSearch(new MemorySearchIndex(), new SearchDictionary());
        var access = new SearchAccess("west", ["read"], (_, _, _) => ValueTask.FromResult(true));
        SearchPlan web = new(new("travel OR accounting")) { Syntax = SearchSyntax.WebSearch };
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.RunAsync(access, web, Token));
        Assert.Empty((await engine.RunAsync(access, web with { Syntax = SearchSyntax.AllWords }, Token)).Hits);
    }

    [Fact]
    public async Task AlertJobRechecksAccessAndRetriesFailedDelivery()
    {
        var store = new MemorySavedSearchStore();
        SearchOwner owner = new("west", "Sam");
        SavedSearch item = await new SavedSearches(store).SaveAsync(owner, "Travel", new(new("travel")), true, [], Token);
        var index = new MemorySearchIndex();
        await index.ApplyAsync(new(new("west", "policy", "1"), 1, new("Travel", "", "read")), Token);
        var host = new AlertHost();
        var job = new SearchAlertJob(store, host, new AdvancedSearch(index, new SearchDictionary()));
        SearchAlertRequest request = new(owner, item.Id);
        JobExecutionContext context = new(Guid.NewGuid(), "search.alert.v1", DateTime.UtcNow, 1);
        await job.ExecuteAsync(request, context, Token);
        Assert.Equal(0, host.Attempts);
        host.Allowed = true;
        await Assert.ThrowsAsync<IOException>(() => job.ExecuteAsync(request, context, Token));
        await job.ExecuteAsync(request, context, Token);
        await job.ExecuteAsync(request, context, Token);
        Assert.Equal(2, host.Attempts);
        Assert.Equal(request.Delivery(2), Assert.Single(host.Delivered));

        await index.ApplyAsync(new(new("west", "policy", "1"), 2, new("Travel", "updated", "read")), Token);
        host.LoseReceipt = true;
        await Assert.ThrowsAsync<IOException>(() => job.ExecuteAsync(request, context, Token));
        host.Allowed = false;
        await job.ExecuteAsync(request, context, Token);
        Assert.Equal(3, host.Attempts);
        Assert.Equal(2, host.Delivered.Count);
    }

    private sealed class AlertHost : ISearchAlertHost
    {
        public bool Allowed { get; set; }
        public int Attempts { get; private set; }
        public bool LoseReceipt { get; set; } = true;
        public HashSet<SearchAlertDelivery> Delivered { get; } = [];

        public Task<SearchAccess?> ResolveAsync(SearchOwner owner, CancellationToken token)
            => Task.FromResult<SearchAccess?>(new(owner.Scope, ["read"], (_, _, _) => ValueTask.FromResult(Allowed)));

        public Task NotifyAsync(SearchAlertRequest request, int version, CancellationToken token)
        {
            Attempts++;
            Delivered.Add(request.Delivery(version));
            if (LoseReceipt)
            {
                LoseReceipt = false;
                throw new IOException();
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Model : ISearchEmbedder
    {
        public ValueTask<SearchVector> EmbedAsync(string text, CancellationToken token)
            => ValueTask.FromResult(new SearchVector("sample", [1, 0]));
    }
}
