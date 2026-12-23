# Craft.Notifications.Jobs (P2.8)

Optional durable channels over the existing Jobs/Outbox, with optional relational inbox and preferences.
For an in-app notification consumer, this is the only additional project reference. The example uses the
configured default recipient key (`KeyType`, long unless overridden).

```csharp
using Craft.Notifications;
using Craft.Jobs;
using Craft.Outbox;

services.AddCraftDbContext<AppDbContext>(options => options.UseSqlServer(connectionString),
    features => features.UseOutbox().UseNotifications());
services.AddCraftNotifications(channels => channels.AddInApp<AppDbContext>());
services.AddCraftNotificationStorage<AppDbContext>();
services.AddCraftJobs<AppDbContext>(jobs => jobs.AddNotificationDelivery());
services.AddCraftNotificationQueue<AppDbContext>();
services.AddCraftJobWorker<AppDbContext>();
```

When an existing context uses tenancy, configure `UseMultiTenancy<TKey>()`,
`UseTenantOutbox<TKey>()` and `UseTenantNotifications<TKey>()` with the tenant's actual key type.
Use the existing trusted [tenant job worker](../Craft.Jobs/README.md). The recipient key may differ
from the tenant key: explicitly use `AddCraftNotifications<TUserKey>`,
`AddInApp<AppDbContext, TUserKey>`, `AddCraftNotificationStorage<AppDbContext, TUserKey>`,
`AddNotificationDelivery<AppDbContext, TUserKey>` and `AddCraftNotificationQueue<AppDbContext, TUserKey>`.
For the inbox and self-service preferences, register Core's `ICurrentUser<TUserKey>` through your
trusted authentication integration. No HTTP context or user impersonation is required for delivery.

Add and apply a migration for **CraftNotifications** and **CraftNotificationPreferences**. Include
`new NotificationFeature()` or `NotificationFeature.ForTenant(tenant)` in design-time configuration.
There is no additional queue table. If all channels/preferences are externally supplied, omit
`UseNotifications`, `AddCraftNotificationStorage` and their migration entirely.

Inject `INotificationQueue<AppDbContext, KeyType>` in the business scope:

```csharp
Result<Guid> queued = queue.Queue(new(recipientId, "orders.ready", "Order ready", "Your order is ready."));
if (queued.IsFailure)
    return queued;

await db.SaveChangesAsync(cancellationToken);
```

Queue validates all requested channels and stages one typed, deterministic-ID job per requested channel.
Use optional `notBefore` and a stable occurrence `notificationId` for scheduled business events.
No internal commit, provider call or separate transaction occurs. Commit/rollback covers all staged
channels and business changes; duplicate committed delivery IDs fail the unit, not silently replace it.
A staging exception requires discarding the unit of work. The stable channel IDs are distinct from the
logical notification ID; a failed email only retries email, not accepted in-app delivery. Preferences
are evaluated on every attempt, including requeue; suppression acknowledges that specific job.
Delivery order is unspecified. Outbox retry/backoff, dead-letter and lease policies apply.
External providers must handle ambiguous acceptance and retries; SMTP cannot guarantee deduplication.

## Self-service

Inject `INotificationInbox<TKey>` and `INotificationPreferences<TKey>`. Neither accepts a recipient ID
or tenant from the request. A trusted established tenant and authenticated actor are required.
- `ListAsync(includeRead, page, pageSize)`: newest first, page 1–10,000 and size 1–100.
- `GetUnreadCountAsync()`, `MarkReadAsync(id)`, `DismissAsync(id)`: scoped to that actor;
  unknown and unauthorized IDs are indistinguishable. Mark read is idempotent; dismissal hides a row
  without deleting its deduplication tombstone. These two commands execute immediately in the
  context's current transaction if present; they do not save unrelated tracked changes.
- `GetAsync(category)` retrieves the exact preference, null category selects the default.
  `SetAsync(preference, category)` stages the preference; the consumer calls SaveChanges. Category
  preferences override the default; if none exists, only in-app is allowed. Concurrent first inserts
  may conflict (retry in a fresh unit of work); subsequent writes use last-writer-wins.

The built-in in-app provider saves a new row in an independent, clean worker context. Repeating the same
delivery preserves its read/dismiss state; conflicting reuse of an ID fails. A concurrent insert may
fail and succeeds as an idempotent replay on retry. Tenant scope is matched to the Craft context
and query predicates include both typed tenant and recipient hashes. Hashes are pseudonymous,
not encryption or an authorization substitute. A producer is trusted to authorize recipient and category;
an external address resolver must enforce current membership and ownership. The inbox is not a public
broadcast service; do not expose the producer to request-controlled arbitrary recipients.

Outbox JSON and inbox rows can contain sensitive text: apply deployment authorization, protections,
retention and safe plain-text rendering. Do not enqueue secrets or authentication tokens. Retention
must preserve deduplication tombstones for the entire replay horizon; automated purge, realtime delivery,
bulk sending, device endpoint management, per-channel delivery history/receipts and admin UI are separate.
