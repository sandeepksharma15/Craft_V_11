namespace Craft.Notifications;

public interface INotificationInbox<TKey> where TKey : notnull
{
    /// <summary>List the authenticated recipient's non-dismissed notifications, newest first.</summary>
    Task<IReadOnlyList<NotificationItem>> ListAsync(bool includeRead = false, int page = 1, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<long> GetUnreadCountAsync(CancellationToken cancellationToken = default);
    Task<bool> MarkReadAsync(Guid id, CancellationToken cancellationToken = default);
    Task<bool> DismissAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface INotificationPreferences<TKey> where TKey : notnull
{
    /// <summary>Read the authenticated recipient's exact preference; null category selects the default.</summary>
    Task<NotificationPreference?> GetAsync(string? category = null, CancellationToken cancellationToken = default);

    /// <summary>Stage the authenticated recipient's preference; SaveChanges commits it.</summary>
    Task SetAsync(NotificationPreference preference, string? category = null, CancellationToken cancellationToken = default);
}
