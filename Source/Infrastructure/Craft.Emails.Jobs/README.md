# Craft.Emails.Jobs (P2.7)

Optional transactional email delivery bridge. Reference this package when email depends
on a committed Craft unit of work; it includes Craft.Emails and Craft.Jobs transitively.

```csharp
using Craft.Emails;
using Craft.Jobs;
using Craft.Outbox;

services.AddCraftSmtpEmails(options =>
{
    options.Host = "smtp.example.com";
    options.SenderAddress = "catalog@example.com";
});

services.AddCraftDbContext<AppDbContext>(options => options.UseSqlServer(connectionString),
    features => features.UseOutbox());
services.AddCraftJobs<AppDbContext>(jobs => jobs.AddEmailDelivery());
services.AddCraftEmailQueue<AppDbContext>();
services.AddCraftJobWorker<AppDbContext>();
```

Compose AddEmailDelivery with any existing typed jobs or ordinary-event fallback. Register
only one dispatcher per context. Tenant consumers configure UseMultiTenancy<TKey>() and
UseTenantOutbox<TKey>(), AddCraftTenantJobs and AddCraftTenantJobWorker using their trusted
directory and authorized tenant source. The email bridge's AddCraftEmailQueue is unchanged.
See [Craft.Jobs](../Craft.Jobs/README.md). Host SMTP settings are shared by default; trusted
tenant-specific provider configuration is an application responsibility.

Inject `IEmailQueue<AppDbContext>` into the same business scope as its context or repository:

```csharp
Result<Guid> queued = queue.Queue(message);
if (queued.IsFailure)
    return queued;

await db.SaveChangesAsync(cancellationToken);
```

Queue validates the message and stages its JSON snapshot using the stable email job name.
It does not commit, call the provider, or begin a second transaction. Supply an optional
notBefore absolute instant and non-empty deliveryId to reserve a stable occurrence.
When an existing unit rolls back, mail rolls back with it. A duplicate committed ID makes
the save fail; it is not a silent replacement. No new table or migration is required beyond
the existing Outbox migration. Configure the hosted/manual worker as usual.

A queued message is limited to 60 KiB serialized JSON (including base64 attachments) to leave
space for the Outbox job envelope. Larger immediate messages are supported within their own
limits; use an application-owned reference-based job for large attachments. Queued snapshots
are stored in the business database's Outbox payload, not encrypted by this bridge. Do not
queue credentials, recovery tokens or sensitive content unless the host has appropriate
protection, authorization, access, expiry and retention policies. Render trusted templates
before scheduling so message content is a snapshot of the business operation.

A fresh scoped handler runs only after commit, using the job ID as the delivery ID, and
reports unsuccessful provider acceptance as job failure. Existing Outbox leases, attempt
limits, backoff, dead-letter replay and retention apply. All failed attempts, including
permanent SMTP rejection, are bounded by the existing attempt policy; no second retry
mechanism or email-status store is introduced. The worker checks trusted tenant identity
before execution; no user impersonation or destination authorization is inferred from a
stored message. The host authorizes who/what may enqueue mail and governs recipient selection.

A stable SMTP Message-ID is not a deduplication guarantee; ambiguity after server acceptance
or lease loss can cause duplicate delivery. Use a provider with durable acceptance/idempotency
where required. Monitor retries and dead letters through the existing trusted Outbox APIs,
set the SMTP timeout below the lease, and plan data retention and delivery status/bounce/
complaint policies separately. No tracking pixels, public send/status endpoints, inbox
delivery guarantee, priority queue or automatic Identity email workflow.
