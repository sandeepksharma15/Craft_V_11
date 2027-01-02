# Craft.Documents.Storage

Adds EF Core version records and private Craft.Files content to Craft.Documents.Management.
Use a dedicated database context factory and call modelBuilder.ConfigureDocuments() in OnModelCreating
(or ConfigureModel on CraftDbContext). Create and apply a migration before deployment.

```csharp
services.AddDbContextFactory<AppDb>(options => options.UseSqlite(connectionString));
services.AddCraftLocalFiles(privateRoot, options => options.UploadTypes["documents"] = new()
{
    MaximumBytes = 1024 * 1024,
    AllowedExtensions = [".txt", ".md"]
});
services.AddSingleton(TimeProvider.System);
services.AddSingleton(new DocumentRetention(TimeSpan.FromDays(90)));
services.AddScoped<DocumentStore<AppDb>>();
```

Use a dedicated absolute root outside the web root. In tenant hosts use AddCraftTenantLocalFiles and
establish the matching trusted tenant for every operation, including retries. Treat the file provider and database as private.
Scan uploads according to your policy and authorize the parent business record before any operation.
Resolve canonical actors, routing and case-sensitive permissions from trusted server data for each request.

| Permission | Access within the actor's scope |
| --- | --- |
| documents.write | Submit new documents and read or revise one's own versions |
| documents.review | Read and decide a pending version assigned to the actor |
| documents.read | Read any approved version |
| documents.retain | Inspect metadata, set or release holds, purge eligible versions and retry failed deletions |

```csharp
DocumentInfo draft = await store.SubmitAsync(owner, reviewer, "Travel policy", "HR", content,
    "travel.txt", token: token);
// In the assigned reviewer's request, use the displayed ID, version number and revision.
DocumentPreview preview = await store.PreviewAsync(reviewer, draft.Id, draft.Version.Number, token);
DocumentInfo approved = await store.DecideAsync(reviewer, draft.Id, draft.Version.Number,
    draft.Revision, true, token: token);
```

Persist draft.Id on the business record. Pass id and previousNumber to SubmitAsync for a replacement.
ListVersionsAsync returns permitted versions newest first, including review details. Map to a limited DTO for readers.
OpenAsync returns an owned FileDownload. Dispose it after streaming and serve attachments with safe headers.
On a stale revision or duplicate version key reload and reconfirm. A rejected version requires a new submission.

Retention starts at submission. An explicit PurgeAsync requires a completed review, expired retention and no hold.
Deletion first prevents new reads, then removes the file. Retry interrupted operations from ListPendingPurgesAsync
using the original revision. A deleted latest version closes that document to new submissions.
Metadata, review history and tombstones remain in the database. Plan separate audit, metadata and backup retention.
These application checks do not provide immutable storage. Use provider enforcement for regulated holds.

File writes and EF commits are separate. The store attempts cleanup on failed database updates.
Reconcile orphaned files after crashes, cancellation or cleanup failures using a grace period and an authoritative
database read. Never delete an object referenced by a committed version. Test your provider's consistency,
scope isolation and recovery behavior before production. See Tests/Infrastructure/Craft.Documents.Tests.

Use FindUnlinkedUploadsAsync on the writer with a trusted provider inventory page
(up to 100 IDs from one document partition), its scope and a retention manager.
Choose a grace period longer than the maximum upload and metadata transaction.
Record the reported IDs in a restricted review queue. Repeat after recovery,
verify partition ownership, outstanding transactions, backups and legal holds
before acting. No files are deleted or moved by this check. Resume interrupted
purges separately with ListPendingPurgesAsync and the original revision.
