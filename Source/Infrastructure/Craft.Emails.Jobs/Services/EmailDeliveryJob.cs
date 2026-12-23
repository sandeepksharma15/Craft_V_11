using Craft.Core.Results;
using Craft.Jobs;

namespace Craft.Emails;

public sealed class EmailDeliveryJob(IMailService mail) : IBackgroundJob<MailRequest>
{
    public async Task ExecuteAsync(MailRequest arguments, JobExecutionContext context, CancellationToken cancellationToken = default)
    {
        Result<Guid> result = await mail.SendAsync(arguments, context.JobId, cancellationToken);

        if (result.IsFailure)
            throw new InvalidOperationException("Email delivery was not accepted.");
    }
}
