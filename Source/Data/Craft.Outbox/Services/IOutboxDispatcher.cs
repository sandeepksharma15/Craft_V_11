using Microsoft.EntityFrameworkCore;

namespace Craft.Outbox;

public interface IOutboxDispatcher<TContext> where TContext : DbContext
{
    /// <summary>Claim and deliver one bounded batch of committed events in this context's partition.</summary>
    Task<OutboxDispatchResult> DispatchAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxDeadLetter>> GetDeadLettersAsync(CancellationToken cancellationToken = default);

    Task<bool> RequeueDeadLetterAsync(Guid eventId, CancellationToken cancellationToken = default);

    /// <summary>Delete at most one batch of successfully delivered events older than the UTC cutoff.</summary>
    Task<int> PurgePublishedAsync(DateTime beforeUtc, CancellationToken cancellationToken = default);
}
