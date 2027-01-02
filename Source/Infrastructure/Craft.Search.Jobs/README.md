# Craft.Search.Jobs

Queue refreshes through the existing Craft.Jobs transactional outbox.

```csharp
services.AddCraftJobs<AppDb>(jobs => jobs.AddSearchSync());
services.AddScoped<ISearchSource, OrderSearchSource>();
services.AddCraftJobWorker<AppDb>();
// In the producer's domain transaction
scheduler.ScheduleSearchSync(new(scopeId, "order", orderId));
await db.SaveChangesAsync(token);
```

Configure outbox persistence and register ISearchIndex on the worker. Only the key is queued.
Load the authoritative current scope, title, body, required permission and revision in ISearchSource.LoadAsync.
Resolve scope through trusted routing. Return a strictly newer null-content change for deleted or hidden records.
Persist the deletion revision in your domain. Throw for transient failures. Never convert an outage to a deletion.
Keep a shared durable provider across workers and readers. Check dead letters and periodically reconcile the index.

## Search alerts

Add AddSearchAlerts() to the jobs registration. Register ISavedSearchStore, AdvancedSearch and an
ISearchAlertHost in the worker. Stage scheduler.ScheduleSearchAlert(owner, searchId, notBefore) and commit.
Each job performs one check. Your scheduler controls the cadence and should stop scheduling deleted searches.
ResolveAsync must reload current access for the named owner. Return null for inactive users. NotifyAsync
must durably accept a generic notification and deduplicate by owner, search ID and version before returning.
Throw on transient failure so the worker retries. Resolve the details with fresh access when opened.

Use request.Delivery(version) as the receiver's unique key. Persist all four values
(scope, subject, search ID and version) alongside the inbox item in one transaction.
Treat a repeated key as acknowledgement. Keep receipts for the full replay window.
An external channel without receiver deduplication can still deliver duplicates.
