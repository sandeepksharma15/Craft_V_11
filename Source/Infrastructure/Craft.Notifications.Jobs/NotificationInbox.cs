using Craft.Core.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Craft.Notifications;

internal sealed class NotificationInbox<TContext, TKey>(TContext context, ICurrentUser<TKey> user, TimeProvider clock)
    : INotificationInbox<TKey> where TContext : DbContext where TKey : notnull
{
    public async Task<IReadOnlyList<NotificationItem>> ListAsync(bool includeRead = false, int page = 1, int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 10000)
            throw new ArgumentOutOfRangeException(nameof(page));
        if (pageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(pageSize));

        return await OwnedRows().Where(row => includeRead || row.ReadOnUtc == null)
            .OrderByDescending(row => row.CreatedOnUtc).ThenByDescending(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(row => new NotificationItem(row.Id, row.Category, row.Title, row.Message, row.Type, row.Priority, row.CreatedOnUtc, row.ReadOnUtc))
            .ToListAsync(cancellationToken);
    }

    public Task<long> GetUnreadCountAsync(CancellationToken cancellationToken = default)
        => OwnedRows().LongCountAsync(row => row.ReadOnUtc == null, cancellationToken);

    public async Task<bool> MarkReadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return await OwnedRows().Where(row => row.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.ReadOnUtc, row => row.ReadOnUtc ?? now), cancellationToken) == 1;
    }

    public async Task<bool> DismissAsync(Guid id, CancellationToken cancellationToken = default)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return await OwnedRows().Where(row => row.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.DismissedOnUtc, now), cancellationToken) == 1;
    }

    private IQueryable<NotificationRecord> OwnedRows()
    {
        string partition = NotificationFeature.Require(context).Partition;
        string recipient = NotificationActor.Hash(user);
        return context.Set<NotificationRecord>().AsNoTracking()
            .Where(row => row.Partition == partition && row.Recipient == recipient && row.DismissedOnUtc == null);
    }
}

internal static class NotificationActor
{
    internal static string Hash<TKey>(ICurrentUser<TKey>? user) where TKey : notnull
    {
        if (user is null || !user.IsAuthenticated || !user.TryGetId(out TKey? key) || !NotificationValidation.IsValidKey(key))
            throw new UnauthorizedAccessException("An authenticated notification recipient is required.");
        return NotificationFeature.HashKey(key);
    }
}
