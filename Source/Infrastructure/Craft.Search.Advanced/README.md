# Craft.Search.Advanced

Compose authorized lexical and semantic search, field filters, highlights, dictionaries, saves and alerts
on top of Craft.Search. Use MemorySearchIndex for a small catalog or Craft.Search.PostgreSQL for shared storage.

```csharp
var dictionary = new SearchDictionary().Add("en", "travel", "trip").Add("fr", "voyage", "trajet");
var engine = new AdvancedSearch(index, dictionary, embedder);
SearchQuery query = new("trip")
{
    Filters = ImmutableDictionary<string, string>.Empty.Add("Team", "Sales")
};
SearchPage page = await engine.RunAsync(access, new(query, "en-US", SearchMode.Hybrid), token);
```

## Filtering and display

Set SearchContent.Fields when indexing. Use up to 24 display-safe, case-sensitive name/value pairs.
Each filter requires an exact match and fields combine with AND. Apply permission checks to every request.
Facet counts cover the authorized union of the ranked windows before the display limit. Each channel reads
up to 50 accessible matches per variant within the provider's 256 candidate cap. Counts describe that
window, not totals across the entire catalog. Render SearchHighlight.Split(hit.Title, page.Terms)
as escaped fragments. Only matched words should receive a mark element.

Register language groups before serving traffic. A region such as en-US falls back to its parent dictionary
when it has no dictionary of its own. Plain queries expand one word at a time up to eight variants including
the original. Quoted, operator and punctuation queries pass through. This is a curated vocabulary, not automatic
translation. Select lexical mode for strict provider syntax.

## Semantic search

Implement ISearchEmbedder with your approved model. Use EmbeddingIndex around the same underlying
index for writes and supply the matching embedder to AdvancedSearch. SearchVector normalizes finite
nonzero vectors with 1–16,000 components. Pin the model name and version, keep dimensions stable and
reindex with newer revisions on model changes. Evaluate external service data handling before sending text.
Semantic search ranks positive cosine similarity within the same model and dimensions. Hybrid search
adds reciprocal rank contributions 1/(60 + rank) per key, once per channel. Lexical results start with
the original query followed by synonym hits. A changed revision never inherits an older score.

## Saved searches, alerts and analytics

```csharp
var saved = new SavedSearches(store);
SavedSearch item = await saved.SaveAsync(owner, "Team trips", plan, true, page.Hits, token);
IReadOnlyList<SearchHit> changes = await saved.CheckAsync(owner, item.Id,
    async (current, ct) => (await engine.RunAsync(freshAccess, current, ct)).Hits, token);
```

Derive SearchOwner from trusted scope and subject. Supply current access on every replay. Store server-created
plans only. A saved query can contain sensitive terms. Protect it with owner isolation, a retention policy and
appropriate storage controls. Use MemorySavedSearchStore for temporary state or PostgreSqlSavedSearchStore
for persistence. DeleteAsync removes the owner's subscription. Alerts compare the latest visible result page
with the previous key/revision set. New, revised and reappearing matches count. Removals alone are silent.
An optional notification callback runs before the version check commits. Deduplicate by owner, saved ID and
version when workers overlap or retry. See Craft.Search.Jobs for scheduling.

Create SearchAnalytics per session. Record completed searches and selections to see counts, empty searches
and mean elapsed time. No raw query or result content enters these counters. The sample vocabulary and
saved-search state are local to the Workspace search page.

Pin saved queries with `new SearchPlan(query, language) { Syntax = index.Syntax }`.
EmbeddingIndex forwards the underlying syntax. AllWords matches all terms in memory.
WebSearch supports PostgreSQL operators including OR and exclusion. AdvancedSearch
rejects mismatched pinned plans before running them. Older plans use Unspecified
and should be reviewed and resaved before switching providers.
