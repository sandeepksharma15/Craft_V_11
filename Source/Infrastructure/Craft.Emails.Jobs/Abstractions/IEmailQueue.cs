using Craft.Core.Results;
using Microsoft.EntityFrameworkCore;

namespace Craft.Emails;

public interface IEmailQueue<TContext> where TContext : DbContext
{
    /// <summary>Stage a validated email in the current unit of work; the caller commits it.</summary>
    Result<Guid> Queue(MailRequest request, DateTimeOffset? notBefore = null, Guid? deliveryId = null);
}
