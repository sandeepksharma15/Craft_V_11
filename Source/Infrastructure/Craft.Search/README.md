# Craft.Search

Provider-neutral search across records, pages and documents. MemorySearchIndex is for small trusted
catalogs on one process. Use Craft.Search.PostgreSQL for shared, durable search with GIN indexes and typo matching.

```csharp
ISearchIndex index = new MemorySearchIndex();
SearchKey key = new("west", "order", "104");
await index.ApplyAsync(new(key, 1, new("Reception scanner", "Technology", "orders.read")));
var access = new SearchAccess("west", ["orders.read"],
    (candidate, revision, token) => ValueTask.FromResult(candidate == key && revision == 1));
IReadOnlyList<SearchHit> hits = await index.SearchAsync(access, new("technology"));
IReadOnlyList<SearchHit> suggestions = await index.SearchAsync(access, new("rece", Suggest: true));
await index.ApplyAsync(new(key, 2, null));
```

- Derive the scope, grants and object access check from the authenticated principal on every request.
  Validate that each candidate still exists at the indexed revision and is readable. Reauthorize selection.
  Never expose a raw index, key mutation, permission list or access predicate as client-controlled data.
- The triple (scope, kind, ID) is case-sensitive. Revisions start above zero and must increase for every
  content, permission or deletion change. Delivering an older or equal revision is a no-op. Tombstones
  keep the latest revision. Do not reuse a key with reset revisions.
- Query text is limited to 200 characters. Enter at least two characters. Limit is 1–50.
  Providers rank up to 256 candidates after scope, kind and permission filtering. The live check runs
  before the requested limit. Highly restricted results may underfill. Scores are provider-specific.
- The memory provider matches all distinct words. Title matches weigh four times as much as body matches.
  Suggestions require title word prefixes. Keys and grants are limited to 160 characters each, title to
  512 characters and body to 256 KiB UTF-8. Supply plain text. Render titles as escaped text.
- To add a provider, derive from SearchIndex, implement monotonic WriteAsync and return ranked,
  prefiltered candidates from FindAsync. Run the shared provider contract in Craft.Search.Tests.
  Keep providers server-side, cap query frequency and protect index content like the original records.

Optional packages include Craft.Search.Jobs, Craft.Search.Documents and Craft.Blazor.Search.
