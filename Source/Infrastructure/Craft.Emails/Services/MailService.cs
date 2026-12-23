using Craft.Core.Results;
using Microsoft.Extensions.Logging;

namespace Craft.Emails;

internal sealed class MailService(IEmailProvider provider, ILogger<MailService> logger) : IMailService
{
    public async Task<Result<Guid>> SendAsync(MailRequest request, Guid? deliveryId = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Result validation = MailRequestValidation.Validate(request, deliveryId);
        if (validation.IsFailure)
            return Result<Guid>.Failure(validation.Errors);

        Guid id = deliveryId ?? Guid.NewGuid();
        MailRequest snapshot = request with
        {
            To = request.To.ToArray(),
            Cc = request.Cc.ToArray(),
            Bcc = request.Bcc.ToArray(),
            Attachments = request.Attachments.Select(attachment =>
                new MailAttachment(attachment.FileName, attachment.Content.ToArray())).ToArray()
        };

        try
        {
            await provider.SendAsync(snapshot, id, cancellationToken);
            return Result<Guid>.Success(id);
        }
        catch (Exception exception)
        {
            cancellationToken.ThrowIfCancellationRequested();

            logger.LogWarning("Email delivery {DeliveryId} failed ({ExceptionType}).", id, exception.GetType().Name);
            return Result<Guid>.Failure(new Error("email.delivery_failed",
                "The provider did not confirm email acceptance.", ErrorKind.Unavailable));
        }
    }
}
