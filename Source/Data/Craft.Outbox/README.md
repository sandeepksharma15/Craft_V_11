# Craft.Outbox

An optional EF Core transactional outbox for Craft. Persist an explicitly staged domain event in the **same database and transaction** as the business write. Deliver committed events later, in a separate worker scope. No mandatory scheduler, message broker, auditing, logging provider or ASP.NET Core dependency.

## Consumer setup

Reference Craft.Outbox and the selected relational EF provider; keep the normal Craft context and migrations. Register a publisher for your destination.

```csharp
using Craft.Outbox;

services.AddCraftDbContext<AppDbContext>(
    options => options.UseSqlServer(configuration.GetConnectionString("Application")),
    features => features.UseSoftDelete().UseOutbox());

services.AddCraftOutbox<AppDbContext, ApplicationPublisher>();
```

For tenant-owned data, reference Craft.MultiTenant, use its trusted scoped identity and replace
`UseOutbox()` with `UseMultiTenancy<TKey>().UseTenantOutbox<TKey>()` (or use the default-key
overloads). The outbox partition is snapshotted from the same `ICurrentTenant<TKey>` and checked
against the tenant feature's actual key, not a caller-supplied string. No missing-tenant fallback.
Numeric, GUID and bounded valid-Unicode string keys are supported. String keys must be canonical
under the database's tenancy collation. The internal table has a parameterized partition filter;
claims, replay and cleanup also explicitly constrain the partition. Low-level design-time options
may use `new OutboxFeature()` or `OutboxFeature.ForTenant(tenant)` alongside the matching tenant
feature, without establishing an active tenant during migrations.

Generate and deploy the new EF migration in the application (same feature configuration in runtime
and design-time contexts). Craft does not create tables at runtime. Use one owning context/outbox
table per physical database. Separate database-routed tenants are processed through their authorized
routed contexts. Never run the same table as both global and tenant-scoped delivery.

## Enqueue with the business write

Domain events use the existing Craft.Domain `IDomainEvent` and `DomainEventBase` contracts.
Choose stable versioned event names; never deserialize CLR types based on stored strings.

```csharp
public sealed class OrderPlaced(Guid orderId) : DomainEventBase
{
    public override string EventType => "orders.placed.v1";
    public Guid OrderId { get; } = orderId;
}

// db is the same scoped AppDbContext that repositories use.
db.Orders.Add(order);
db.EnqueueOutbox(new OrderPlaced(order.Id));
await db.SaveChangesAsync(cancellationToken);
```

Enqueue serializes an immutable payload snapshot (maximum 64 KiB of UTF-8 JSON), validates event
identity, UTC occurrence and name (1–128 ASCII letters/digits or '.', '-', '_', ':'), then stages
one mapped row. The original event ID is the unique primary key. There is no I/O, save or
publication at enqueue. A duplicate persisted ID fails the unit rather than silently accepting
a different payload. If database-generated IDs are needed, execute the first save and enqueue
plus second save in the same explicit transaction, then commit; dispose the context on rollback.
A provider execution-strategy retry must repeat the whole unit with a fresh context and preserve
the business operation's idempotency. Staged outbox rows count in the first SaveChanges result;
the existing audit completion write remains separate within the transaction.

There is no implicit aggregate scanning or event-buffer clearing: if using `IHasDomainEvents`,
explicitly enqueue the intended buffered events and clear them only after the unit commits
(including an outer transaction). Do not emit external effects from a save callback.
Avoid secrets, unnecessary personal data, large attachments and mutable entity graphs in
event DTOs. Raw SQL and bulk repository operations do not generate events automatically.

## Deliver in a new worker scope

```csharp
public sealed class ApplicationPublisher(IMessageBus bus) : IOutboxPublisher
{
    public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        => bus.SendAsync(message.EventType, message.EventId, message.Payload, cancellationToken);
}

// In the application's poller or job, once per batch:
await using AsyncServiceScope scope = services.CreateAsyncScope();
// Establish the authorized tenant before resolving a tenant-scoped dispatcher.
var dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher<AppDbContext>>();
OutboxDispatchResult result = await dispatcher.DispatchAsync(cancellationToken);
```

`IMessageBus` above represents the application's own destination adapter, not a Craft contract.
The publisher should acknowledge durable acceptance and use the supplied EventId as the
idempotency key. Route by an allowlisted stable name; deserialize only the matching known payload.
For tenant delivery, the publisher receives the established tenant via the usual scoped
identity service; establish it in a **fresh** trusted scope before resolving the dispatcher.
Never take a tenant ID directly from an event body or untrusted job argument.

The dispatcher refuses active/ambient/enlisted transactions and unsaved changes. It reads
eligible committed rows without tracking, then claims each message with a single conditional
database update, attempts counter and unique expiring lease token. Competing workers cannot
both claim an unexpired lease. Completion/failure updates must still own that token.
No transaction is held while the external publisher runs. If a process crashes (including
after an external effect succeeds but before its acknowledgement), the lease expires and
the event may be delivered again. **At-least-once semantics, not exactly-once**: design
idempotent destination handlers; no guarantee of strict FIFO ordering or eventual success
after exhaustion. A lost lease is counted rather than acknowledged by a stale worker.
Keep the publisher timeout below the lease duration, clocks synchronized, and avoid sharing
the worker's EF context with publisher business operations. Use separate contexts for effects.

```csharp
services.AddCraftOutbox<AppDbContext, ApplicationPublisher>(new OutboxOptions
{
    BatchSize = 25,
    MaximumAttempts = 5,
    LeaseDuration = TimeSpan.FromMinutes(2),
    InitialRetryDelay = TimeSpan.FromSeconds(10),
    MaximumRetryDelay = TimeSpan.FromMinutes(15)
});
```

Defaults are batch 50, five claims including abandoned claims, two-minute lease,
10-second initial backoff doubling to a 15-minute cap. Configuration validates bounds.
Cancellation leaves the claimed row available after the lease; when the final claim
expires or fails, it is dead-lettered. Infrastructure/database failures propagate; a
publisher failure records only event ID, attempt and exception type in the host's ILogger,
not payload or exception details. A process can dispatch another batch after a poll
interval; an empty result may also mean another worker won the claims, delayed retries or
a different tenant.

## Operations

`GetDeadLettersAsync()` lists one bounded oldest-first batch of metadata only.
`RequeueDeadLetterAsync(id)` explicitly resets attempts and scheduling, retaining the same
event ID. `PurgePublishedAsync(beforeUtc)` deletes at most one configured batch of
successfully published rows older than the cutoff. These are trusted worker/maintenance
APIs, not public HTTP endpoints. Keep deduplication retention in the destination independent
of outbox retention; purging a published row removes the database's duplicate-ID check for it.

The overload `EnqueueOutbox(domainEvent, notBefore)` delays eligibility to a supplied absolute instant; offsets are normalized to UTC. `OutboxMessage.Attempt` reports the one-based claim number.

Applications own scheduling, tenant enumeration/authorization, destination idempotency,
timeouts, relay/destination monitoring, backlog and dead-letter alerts, retention, encryption,
database permissions, deployment migrations, backups and disaster recovery. Core/domain and
ordinary repositories are not coupled to the outbox. [Craft.Jobs](../../Infrastructure/Craft.Jobs/README.md) provides optional typed jobs and native/manual polling using this same table; a destination inbox, broker adapter, email/notification delivery and management UI remain separate.
