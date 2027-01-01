# Craft.Reporting.Jobs

Queue a report for a future time using Craft.Jobs and deliver one attachment through Craft.Emails. The only application payload in the outbox is a subscription ID. Report data and the recipient are resolved in a fresh worker scope at execution time.

```csharp
using Craft.Jobs;
using Craft.Outbox;
using Craft.Reporting.Jobs;

services.AddCraftDbContext<AppDbContext>(options => options.UseSqlServer(connection),
    features => features.UseOutbox());
services.AddScoped<IReportSubscriptionSource, AccountReports>();
services.AddCraftJobs<AppDbContext>(jobs => jobs.AddReportDelivery());
services.AddCraftJobWorker<AppDbContext>();
```

Register a Craft.Emails provider and apply the outbox migration. AddReportDelivery can be composed with your existing handlers. Register a ReportWriter instance for a custom PDF font. For tenant jobs use Craft.Jobs tenant registration and its trusted tenant source.

```csharp
Guid id = scheduler.ScheduleReport(subscriptionId, nextRunUtc);
await db.SaveChangesAsync(token);
```

Resolve scheduler as IJobScheduler for the same context. Enqueue in an authorized operation. Each call stages one delivery. For recurring schedules the application owns the calendar, time zone and a durable unique occurrence ID. Pass that ID as jobId and commit the schedule cursor with the job.

Implement IReportSubscriptionSource.LoadAuthorizedAsync. Verify the subscription belongs to the active scope and is enabled, check current permissions and recipient ownership, and load only authorized data. Return null to acknowledge an unavailable subscription. Otherwise return a ReportMessage containing the verified address, subject, plain text body, report snapshot and format. Throw for transient failures. Apply the mail provider's limits including the Craft.Emails 10 MiB attachment cap.

Each retry rebuilds the document from current data and passes the stable job ID to the mail service. Provider acceptance does not guarantee inbox delivery. Deduplicate at the provider where possible, monitor failed jobs, and prefer controlled links for sensitive reports.
