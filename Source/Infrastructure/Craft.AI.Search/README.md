# Craft.AI.Search

Use AiSearchEmbedder with Craft.Search.Advanced to embed queries and indexed content through the same
versioned model. Indexing and semantic queries require ai.embed. Use distinct authorized sessions for a
background indexer and a requesting user. Reindex with increased revisions on model changes.

```csharp
var embedder = new AiSearchEmbedder(session, "approved-model-v1");
var writer = new EmbeddingIndex(index, embedder);
await writer.ApplyAsync(change, token);
var engine = new AdvancedSearch(index, dictionary, embedder);
var assistant = new SearchAssistant(session, engine);
var plan = new SearchPlan(new SearchQuery("travel"), "en", SearchMode.Hybrid);
AiAnswer answer = await assistant.AskAsync(question, plan, access, LoadEvidenceAsync, token);
```

Build SearchAccess for the same authenticated actor as the session. The server must resolve each hit
against the authoritative record and return SearchEvidence with that record's exact key, revision and
permitted plain text excerpt. Return null if revoked or missing. Keep excerpts short enough for the input
budget. Never trust client-supplied context. SearchAssistant takes up to five authorized results and
rechecks each candidate before grounding. Stale or mismatched evidence is skipped. With no evidence,
the assistant returns a no-match response without invoking chat. Semantic retrieval may still use an embedding.
Use lexical mode to avoid the embedding call. Verify scope and permissions again when opening a reference.
