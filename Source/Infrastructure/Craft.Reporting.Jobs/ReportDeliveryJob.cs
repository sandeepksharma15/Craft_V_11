using Craft.Core.Results;
using Craft.Emails;
using Craft.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Craft.Reporting.Jobs;

public sealed record ReportDelivery(Guid SubscriptionId);

public sealed record ReportMessage(string Recipient, string Subject, string Body,
    ReportDocument Document, ReportFormat Format);

public interface IReportSubscriptionSource
{
    /// <summary>Resolve the recipient and generate authorized data in the current worker scope.
    /// Return null for revoked, missing or disabled subscriptions. Throw for transient failures.</summary>
    Task<ReportMessage?> LoadAuthorizedAsync(Guid subscriptionId, CancellationToken token);
}

public sealed class ReportDeliveryJob(IReportSubscriptionSource source, IMailService mail, ReportWriter? writer = null)
    : IBackgroundJob<ReportDelivery>
{
    public async Task ExecuteAsync(ReportDelivery arguments, JobExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (arguments.SubscriptionId == Guid.Empty)
            throw new ArgumentException("A report subscription ID is required.", nameof(arguments));

        ReportMessage? message = await source.LoadAuthorizedAsync(arguments.SubscriptionId, cancellationToken);
        if (message is null)
            return;

        ReportFile file = (writer ?? new ReportWriter()).Write(message.Document, message.Format, cancellationToken);
        var request = new MailRequest([message.Recipient], message.Subject)
        {
            TextBody = message.Body,
            Attachments = [new MailAttachment($"report.{file.Extension}", file.Content)]
        };
        Result<Guid> result = await mail.SendAsync(request, context.JobId, cancellationToken);
        if (result.IsFailure)
            throw new InvalidOperationException("Report delivery was not accepted.");
    }
}

public static class ReportScheduling
{
    public static JobRegistrationBuilder<TContext> AddReportDelivery<TContext>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext
        => jobs.Add<ReportDeliveryJob, ReportDelivery>("report.deliver.v1");

    public static Guid ScheduleReport<TContext>(this IJobScheduler<TContext> scheduler,
        Guid subscriptionId, DateTimeOffset notBefore, Guid? jobId = null) where TContext : DbContext
    {
        if (subscriptionId == Guid.Empty)
            throw new ArgumentException("A report subscription ID is required.", nameof(subscriptionId));

        return scheduler.Schedule<ReportDeliveryJob, ReportDelivery>(new(subscriptionId), notBefore, jobId);
    }
}
