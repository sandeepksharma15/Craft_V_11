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
