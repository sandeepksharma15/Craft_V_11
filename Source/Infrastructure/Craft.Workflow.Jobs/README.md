# Craft.Workflow.Jobs

Optional EF Core history, delayed escalation and in-app notification delivery for Craft.Workflow.
Use a CraftDbContext with the outbox enabled. Call modelBuilder.ConfigureWorkflow() in ConfigureModel,
create and apply a migration including the outbox and workflow rows, then configure the host.

```csharp
services.AddScoped<IWorkflowDirectory, PurchaseDirectory>();
services.AddScoped<WorkflowStore<AppDb>>();
services.AddCraftNotifications<string>(channels => channels.Add<MyInbox>(NotificationChannel.InApp));
services.AddCraftNotificationQueue<AppDb, string>();
services.AddCraftJobs<AppDb>(jobs => jobs.AddWorkflowDeadlines().AddNotificationDelivery<AppDb, string>());
services.AddCraftJobWorker<AppDb>();
```

Merge registrations with existing job and notification configuration. Run the worker in the consuming host.
Implement IWorkflowDirectory.Resolve with immutable policies indexed by name and version. In ResolveEscalationAsync,
use the persisted scope, state and current directory grants to choose a different eligible reviewer.
Throw on transient lookup failure. Monitor retries and dead letters, including missing escalation targets.
Use globally unique string recipient IDs and a channel that deduplicates DeliveryId and rechecks access.
Messages contain a generic assignment or completion notice. They can arrive after another decision.
Keep workflow IDs globally unique across scopes. Use a worker with access to the correct database.

```csharp
// Authorize access to the business record before reading the associated workflow.
WorkflowInstance request = await store.LoadAsync(scopeId, workflowId, token)
    ?? throw new InvalidOperationException("Unknown request.");
if (request.Current.Revision != expectedRevision)
    throw new DbUpdateConcurrencyException();

WorkflowInstance updated = request.Decide(reviewer, "Reject", clock.GetUtcNow(), reason: reason);
await store.StageAsync(updated, token);
await db.SaveChangesAsync(token);
```

Stage the submission from WorkflowInstance.Start the same way. Use one fresh unit of work per command.
Commit domain changes, the new row and outbox together. The primary key on ID and revision prevents simultaneous
writes. On conflict discard the scope and reload before reconfirming. Distinguish duplicate keys from other
database failures with provider-specific handling. The deadline payload contains only ID and revision. Replaced
and completed revisions are skipped on delivery. Use database permissions to block updates and deletes on
workflow history. The store is append-only through its API and provides no tamper proofing.

See Tests/Infrastructure/Craft.Workflow.Tests for SQLite wiring and an in-process notification channel.

User lookups filter scope before resolving a definition. The trusted deadline worker looks up
the globally unique ID in its configured database. PostgreSQL history comparisons account for
microsecond timestamp precision while checking every prior revision. To exercise the isolated
database test set CRAFT_WORKFLOW_POSTGRESQL to a PostgreSQL test connection with CREATEDB.
