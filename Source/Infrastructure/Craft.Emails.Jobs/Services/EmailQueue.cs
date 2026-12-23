using System.Text.Json;
using Craft.Core.Results;
using Craft.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Craft.Emails;

internal sealed class EmailQueue<TContext>(IJobScheduler<TContext> scheduler) : IEmailQueue<TContext>
    where TContext : DbContext
{
    public Result<Guid> Queue(MailRequest request, DateTimeOffset? notBefore = null, Guid? deliveryId = null)
    {
        Result validation = MailRequestValidation.Validate(request, deliveryId);
        if (validation.IsFailure)
            return Result<Guid>.Failure(validation.Errors);

        // Leave room for the stable job envelope within Outbox's 64 KiB limit.
        if (JsonSerializer.SerializeToUtf8Bytes(request).Length > 60 * 1024)
            return Result<Guid>.Failure(new Error("email.queue_size", "Queued email JSON must not exceed 60 KiB.",
                ErrorKind.Validation, "message"));

        return Result<Guid>.Success(scheduler.Schedule<EmailDeliveryJob, MailRequest>(request, notBefore, deliveryId));
    }
}
