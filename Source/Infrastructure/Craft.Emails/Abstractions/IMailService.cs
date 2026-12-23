using Craft.Core.Results;

namespace Craft.Emails;

public interface IMailService
{
    /// <summary>Send immediately. Success means provider acceptance, not inbox delivery.</summary>
    Task<Result<Guid>> SendAsync(MailRequest request, Guid? deliveryId = null, CancellationToken cancellationToken = default);
}

public interface IEmailProvider
{
    /// <summary>Accept a validated message; throw on failure. The delivery ID is stable across retries.</summary>
    Task SendAsync(MailRequest request, Guid deliveryId, CancellationToken cancellationToken = default);
}
