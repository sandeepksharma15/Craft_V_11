using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Craft.Outbox;

internal sealed class OutboxDispatcher<TContext>(TContext context, IOutboxPublisher publisher, TimeProvider clock,
    ILogger<OutboxDispatcher<TContext>> logger, OutboxOptions options) : IOutboxDispatcher<TContext>
    where TContext : DbContext
{
    #region Methods

    public async Task<OutboxDispatchResult> DispatchAsync(CancellationToken cancellationToken = default)
    {
        IQueryable<OutboxRecord> rows = GetRows();
        List<OutboxRecord> candidates = await Available(rows, UtcNow()).AsNoTracking()
            .OrderBy(row => row.AvailableOnUtc).ThenBy(row => row.EventId)
            .Take(options.BatchSize).ToListAsync(cancellationToken);

        int published = 0;
        int retried = 0;
        int dead = 0;
        int lost = 0;

        foreach (OutboxRecord candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DateTime now = UtcNow();
            IQueryable<OutboxRecord> eligible = Available(rows, now)
                .Where(row => row.EventId == candidate.EventId && row.Attempts == candidate.Attempts);

            if (candidate.Attempts >= options.MaximumAttempts)
            {
                // A worker may have crashed during the last permitted attempt.
                int expired = await eligible.ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.DeadLetteredOnUtc, now)
                    .SetProperty(row => row.LeaseToken, (Guid?)null)
                    .SetProperty(row => row.LeaseUntilUtc, (DateTime?)null), cancellationToken);
                dead += expired;
                continue;
            }

            Guid lease = Guid.NewGuid();
            int claimed = await eligible.ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.Attempts, row => row.Attempts + 1)
                .SetProperty(row => row.LeaseToken, lease)
                .SetProperty(row => row.LeaseUntilUtc, now + options.LeaseDuration), cancellationToken);

            if (claimed == 0)
                continue;

            int attempt = candidate.Attempts + 1;
            IQueryable<OutboxRecord> owned = rows.Where(row => row.EventId == candidate.EventId && row.LeaseToken == lease);
            bool succeeded = false;
            try
            {
                await publisher.PublishAsync(new OutboxMessage(candidate.EventId, candidate.EventType,
                    DateTime.SpecifyKind(candidate.OccurredOnUtc, DateTimeKind.Utc), candidate.Payload) { Attempt = attempt }, cancellationToken);
                succeeded = true;
            }
            catch (Exception exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.LogWarning("Outbox delivery {EventId}, attempt {Attempt}, failed ({ExceptionType}).",
                    candidate.EventId, attempt, exception.GetType().Name);
            }

            now = UtcNow();
            int updated;
            if (succeeded)
            {
                updated = await owned.ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.PublishedOnUtc, now)
                    .SetProperty(row => row.LeaseToken, (Guid?)null)
                    .SetProperty(row => row.LeaseUntilUtc, (DateTime?)null), cancellationToken);
                published += updated;
            }
            else if (attempt >= options.MaximumAttempts)
            {
                updated = await owned.ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.DeadLetteredOnUtc, now)
                    .SetProperty(row => row.LeaseToken, (Guid?)null)
                    .SetProperty(row => row.LeaseUntilUtc, (DateTime?)null), cancellationToken);
                dead += updated;
            }
            else
            {
                updated = await owned.ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.AvailableOnUtc, now + options.RetryDelay(attempt))
                    .SetProperty(row => row.LeaseToken, (Guid?)null)
                    .SetProperty(row => row.LeaseUntilUtc, (DateTime?)null), cancellationToken);
                retried += updated;
            }

            if (updated == 0)
                lost++;
        }

        return new OutboxDispatchResult(published, retried, dead, lost);
    }

    public async Task<IReadOnlyList<OutboxDeadLetter>> GetDeadLettersAsync(CancellationToken cancellationToken = default)
        => await GetRows().AsNoTracking().Where(row => row.DeadLetteredOnUtc != null)
            .OrderBy(row => row.DeadLetteredOnUtc).ThenBy(row => row.EventId).Take(options.BatchSize)
            .Select(row => new OutboxDeadLetter(row.EventId, row.EventType, row.Attempts,
                DateTime.SpecifyKind(row.DeadLetteredOnUtc!.Value, DateTimeKind.Utc)))
            .ToListAsync(cancellationToken);

    public async Task<bool> RequeueDeadLetterAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        DateTime now = UtcNow();
        int updated = await GetRows().Where(row => row.EventId == eventId && row.DeadLetteredOnUtc != null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Attempts, 0)
                .SetProperty(row => row.DeadLetteredOnUtc, (DateTime?)null)
                .SetProperty(row => row.AvailableOnUtc, now), cancellationToken);
        return updated == 1;
    }

    public async Task<int> PurgePublishedAsync(DateTime beforeUtc, CancellationToken cancellationToken = default)
    {
        if (beforeUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The retention cutoff must be UTC.", nameof(beforeUtc));

        IQueryable<OutboxRecord> published = GetRows().Where(row => row.PublishedOnUtc < beforeUtc);
        List<Guid> ids = await published.OrderBy(row => row.PublishedOnUtc).ThenBy(row => row.EventId)
            .Select(row => row.EventId).Take(options.BatchSize).ToListAsync(cancellationToken);

        return await published.Where(row => ids.Contains(row.EventId)).ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<OutboxRecord> GetRows()
    {
        string partition = OutboxFeature.Require(context).Partition;

        if (context.Database.CurrentTransaction is not null || Transaction.Current is not null
            || context.Database.GetEnlistedTransaction() is not null || context.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Dispatch and maintenance require a separate committed worker scope without an active transaction or pending writes.");

        return context.Set<OutboxRecord>().Where(row => row.Partition == partition);
    }

    private static IQueryable<OutboxRecord> Available(IQueryable<OutboxRecord> rows, DateTime now)
        => rows.Where(row => row.PublishedOnUtc == null && row.DeadLetteredOnUtc == null && row.AvailableOnUtc <= now
            && (row.LeaseUntilUtc == null || row.LeaseUntilUtc <= now));

    private DateTime UtcNow() => clock.GetUtcNow().UtcDateTime;

    #endregion
}
