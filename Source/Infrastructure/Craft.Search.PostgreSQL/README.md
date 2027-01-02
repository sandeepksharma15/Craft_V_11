# Craft.Search.PostgreSQL

Native PostgreSQL search for Craft.Search. Tested on PostgreSQL 17 with pg_trgm. Requires Npgsql.
No Elasticsearch service is required.

## Provisioning

Run PostgreSqlSearchIndex.SchemaSql in a migration with a role allowed to install pg_trgm, or run InitializeAsync
once during provisioning. Use a trusted fixed search_path resolving both the application schema and extension.
Restrict CREATE on the path to trusted roles. Give the application SELECT, INSERT and UPDATE on craft_search_v1.
Existing tables are preserved. Schema changes require explicit migrations.

```csharp
await using var dataSource = NpgsqlDataSource.Create(connectionString);
var index = new PostgreSqlSearchIndex(dataSource);
await index.InitializeAsync(token); // Setup only
await index.ApplyAsync(new(new("west", "asset", "1"), 1,
    new("Scanner", "East wing service", "assets.read")), token);
IReadOnlyList<SearchHit> matches = await index.SearchAsync(access, new("scaner", "asset"), token);
```

In a service host, register NpgsqlDataSource as a shared, container-owned singleton and map
ISearchIndex to PostgreSqlSearchIndex. Use a dedicated read-only role for query-only hosts.
Construct SearchAccess from current scope, permissions and a live object/revision check.

| Example | Meaning |
| --- | --- |
| east wing | Both words |
| "east wing" | Phrase |
| scanner OR counter | Either term |
| east -scanner | Exclude scanner |
| scaner | Single-word fuzzy title fallback |
| new SearchQuery("sca", Suggest: true) | Title word prefix |

The stored tsvector uses the simple dictionary, weighting the title A and body B.
websearch_to_tsquery parses bound text. ts_rank_cd, exact-title bonuses and word similarity affect ranking.
Single alphanumeric terms of at least four characters also use the pg_trgm similarity and word similarity
operators. Tune thresholds on the database role after testing real data. Prefix queries use a separate
title GIN index. Punctuation and stemming follow PostgreSQL rules. The simple dictionary does not stem.
For languages needing specialized tokenization, use a matching document and query configuration and rebuild.
This provider does not implement Elasticsearch APIs, cluster management or vector search.

For rebuilds, replay authoritative records with revisions and include deletions. When changing analyzers or
projection rules, populate a fresh schema and catch up changes before switching readers. Inspect query plans
and set appropriate statement timeouts, especially for broad or negative queries.
Set CRAFT_SEARCH_POSTGRESQL to a disposable database and run
`dotnet test --project Tests/Infrastructure/Craft.Search.Tests -c Release`.

## Phase I upgrade

Apply the refreshed SchemaSql before deploying updated readers and writers. It adds indexed JSONB fields,
model identifiers and real array coordinates. Backfill old content with increasing revisions to populate these
values. For semantic mode install the pgvector server package, then provision VectorSchemaSql after SchemaSql
or call InitializeVectorsAsync in setup. Lexical-only deployments do not require the vector extension.

The optional stored generated vector column mirrors coordinates atomically, including on deletion.
Budget disk and migration time for both representations. Search computes exact cosine distances for matching
models and dimensions. Benchmark on your data before enabling large-catalog queries. No approximate index
is created. pgvector 0.8 on PostgreSQL 17 was used for local verification.

Provision PostgreSqlSavedSearchStore.SchemaSql separately for saved queries and alerts. Grant the trusted
service role SELECT, INSERT, UPDATE and DELETE on craft_saved_search_v1. Scope and subject must be
resolved by the server. Protect saved terms, keys and revisions as private data.
