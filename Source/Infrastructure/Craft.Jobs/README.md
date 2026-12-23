# Craft.Jobs

Optional durable background jobs using the existing Craft.Outbox table. Stage work in the
business transaction, then execute committed jobs in separate dependency-injection scopes.
No Hangfire, broker, database provider or separate job store is required. Craft.MultiTenant
brings the shared ASP.NET Core runtime transitively, including for global jobs.

## Consumer setup

Reference Craft.Jobs and your relational provider. Enable the outbox in your existing
Craft context, then explicitly register handlers with stable, versioned names.

```csharp
using Craft.Jobs;
using Craft.Outbox;

services.AddCraftDbContext<AppDbContext>(options => options.UseSqlServer(connectionString),
    features => features.UseOutbox());

services.AddCraftJobs<AppDbContext>(jobs => jobs
    .Add<RefreshProductJob, RefreshProductArguments>("products.refresh.v1"));

services.AddCraftJobWorker<AppDbContext>();
```

Apply the application's normal outbox migration before starting a worker. There is no
additional jobs migration. Implement the registered contract; use normal scoped
dependencies and an application-owned idempotent effect.

```csharp
public sealed record RefreshProductArguments(int ProductId);

public sealed class RefreshProductJob(IProductProjection projection)
    : IBackgroundJob<RefreshProductArguments>
{
    public Task ExecuteAsync(RefreshProductArguments arguments, JobExecutionContext context,
        CancellationToken cancellationToken = default)
        => projection.RefreshAsync(arguments.ProductId, context.JobId, cancellationToken);
}
```

`IProductProjection` represents an application service, not a Craft API.
Parameterless jobs implement `IBackgroundJob` and register with `Add<TJob>(name)`.

Inject the scoped `IJobScheduler<AppDbContext>` alongside the same context or repository:

```csharp
Guid jobId = scheduler.Schedule<RefreshProductJob, RefreshProductArguments>(new(product.Id));
await db.SaveChangesAsync(cancellationToken);

// Or stage work with a UTC instant (an offset is normalized to UTC).
scheduler.Schedule<RefreshProductJob, RefreshProductArguments>(
    new(product.Id), notBefore: DateTimeOffset.UtcNow.AddMinutes(10));
await db.SaveChangesAsync(cancellationToken);
```

Scheduling takes a JSON argument snapshot (the full envelope is limited to 64 KiB),
returns a generated or explicitly supplied non-empty `jobId`, and never saves or
executes work. Rollback rolls back jobs too. Duplicate IDs fail the save rather than
silently duplicating or replacing work. A not-before instant defines eligibility, not
a real-time execution deadline. Use small versioned DTOs and validate business arguments
in the handler. Only registered names and argument types can execute; `craft.jobs:`
is a reserved outbox event prefix. No stored CLR names or arbitrary method invocation.

If the application already publishes ordinary outbox events, replace its
`AddCraftOutbox<AppDbContext, ApplicationPublisher>()` registration with
`AddCraftJobs<AppDbContext, ApplicationPublisher>(jobs => ...)`. That publisher handles
non-job events in fresh scopes. Register one dispatcher per context; unknown job names
or non-job events without a registered destination fail rather than being acknowledged.

## Tenant jobs

Use the normal established tenancy and tenant outbox configuration:

```csharp
services.AddCraftDbContext<AppDbContext>(options => options.UseSqlServer(connectionString),
    features => features.UseMultiTenancy<long>().UseTenantOutbox<long>());
services.AddCraftTenantJobs<AppDbContext, long>(jobs => jobs
    .Add<RefreshProductJob, RefreshProductArguments>("products.refresh.v1"));
services.AddCraftTenantJobWorker<AppDbContext, long, AuthorizedJobTenants>();
```

Register the application's usual trusted `ITenantStore<long>` and tenant services.
`AuthorizedJobTenants` implements `IJobTenantSource`, returning a bounded page of
canonical identifiers authorized for system processing. It is application-owned,
not an HTTP request or a list supplied through job arguments. Choose paging/rotation
so every authorized tenant receives service. The worker queries the authoritative
directory, skips inactive/missing tenants, and establishes a fresh scope before
resolving the context; the handler revalidates the same identifier and key before
execution. Scoped tenant identity must match the context's persistence feature.
Database-per-tenant routing must use the established tenant before context creation.
Source and directory failures do not silently authorize another tenant.

These are system jobs, not impersonated user requests. Applications own authorization
to schedule, handler-specific business authorization, and any user/actor context.
For ordinary event delivery alongside tenant jobs, use
`AddCraftTenantJobs<AppDbContext, long, ApplicationPublisher>(...)`.
Default-key overloads follow the configured Craft key type.

## Execution and operations

The hosted worker is optional; schedule-only hosts do not need to start it. For an
application-owned scheduler or explicit migration/startup ordering:

```csharp
services.AddCraftJobWorker<AppDbContext>(runHosted: false);
// Once migrations are applied, resolve IJobWorker<AppDbContext> in your worker host.
JobPollResult poll = await worker.RunOnceAsync(cancellationToken);
```

Tenant manual workers use the corresponding tenant registration with `runHosted: false`.
Native hosted polling defaults to five seconds between completed polls, one bounded
outbox batch per authorized tenant and up to 100 tenant identifiers per poll. Set
`JobWorkerOptions` and the existing `OutboxOptions` to the workload. Failed partitions
are reported separately; other tenant partitions can continue. Processing is sequential
within a poll, with database claims coordinating multiple workers.

The handler receives a stable JobId, name, original UTC creation timestamp and
one-based claim Attempt. Delivery inherits expiring fenced leases, retry backoff,
attempt exhaustion, dead-letter metadata/requeue and bounded published-row cleanup
from [Craft.Outbox](../../Data/Craft.Outbox/README.md). A job can run more than once,
including if a handler outlives its lease or crashes after an effect. Set appropriate
timeouts, honor cancellation, and implement idempotency with JobId at the destination.
A handler may commit its own business changes in its fresh context; that commit and
the outbox acknowledgement are separate. Never assume exactly-once or strict ordering.

Use existing partition-authorized outbox maintenance APIs for dead-letter replay and
retention. The host owns observability, quotas, payload protection, clock
synchronization, recovery and alerting. For recurring work, a trusted external/host
trigger can schedule durable individual occurrences; it owns recurrence definitions,
missed occurrence policy, stable occurrence IDs and retention. A native cron engine,
pending-job cancellation/deletion, Hangfire adapter, dashboard and destination inbox
are not included. They can be added separately when a consumer needs them.
