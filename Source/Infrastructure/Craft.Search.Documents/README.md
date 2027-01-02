# Craft.Search.Documents

Build a search change from a trusted Craft.Documents.Storage version. Supply a scoped service identity
with documents.read and the matching file partition. Only approved versions produce content.

```csharp
SearchChange change = await DocumentSearch.LoadAsync(store, reader, documentId, number, eventRevision, token);
await index.ApplyAsync(change, token);
```

Each version has its own key. Readable UTF-8 .txt and .md files contribute the first 65,536 UTF-16 code units.
Other formats contribute title and category. For PDF and DOCX, use an isolated extraction pipeline with
Craft.Documents and enforce your upload scanning and size limits before indexing.
Do not project private content into a broader grant. Recheck the parent, version and current authorization
on search and open. Supply a monotonic source revision including purge events. Queue refreshes after approval,
permission changes and purge. Missing, pending and rejected versions produce tombstones. Schedule reconciliation
for gaps between document commits and queueing. Protect index backups under the same retention policy.
