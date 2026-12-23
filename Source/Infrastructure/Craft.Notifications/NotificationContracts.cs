using Craft.Core.Results;

namespace Craft.Notifications;

public interface INotificationChannel<TKey> where TKey : notnull
{
    /// <summary>Accept one channel delivery in the established scope; throw on failure. Use DeliveryId for deduplication.</summary>
    Task DeliverAsync(NotificationDelivery<TKey> delivery, CancellationToken cancellationToken = default);
}

public interface INotificationPreferenceReader<TKey> where TKey : notnull
{
    /// <summary>Resolve the effective recipient preference within the trusted delivery scope.</summary>
    Task<NotificationPreference?> FindAsync(TKey recipientId, string category, CancellationToken cancellationToken = default);
}

public interface INotificationService<TKey> where TKey : notnull
{
    Result Validate(NotificationRequest<TKey> request);

    /// <summary>Deliver one channel immediately, applying current preferences. Acceptance is not proof of receipt.</summary>
    Task<Result<NotificationDeliveryOutcome>> DeliverAsync(NotificationDelivery<TKey> delivery, CancellationToken cancellationToken = default);
}
