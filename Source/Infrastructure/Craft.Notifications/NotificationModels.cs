namespace Craft.Notifications;

[Flags]
public enum NotificationChannel
{
    None = 0, InApp = 1, Email = 2, Push = 4, Sms = 8, Webhook = 16,
    All = InApp | Email | Push | Sms | Webhook
}

public enum NotificationType { Info, Success, Warning, Error, System, Action, Reminder, Alert }

public enum NotificationPriority { Low, Normal, High, Urgent }

public sealed record NotificationRequest<TKey>(TKey RecipientId, string Category, string Title, string Message) where TKey : notnull
{
    public NotificationChannel Channels { get; init; } = NotificationChannel.InApp;
    public NotificationType Type { get; init; } = NotificationType.Info;
    public NotificationPriority Priority { get; init; } = NotificationPriority.Normal;
}

public sealed record NotificationDelivery<TKey>(Guid NotificationId, Guid DeliveryId, NotificationChannel Channel,
    NotificationRequest<TKey> Request) where TKey : notnull;

public sealed record NotificationPreference(NotificationChannel EnabledChannels = NotificationChannel.InApp,
    NotificationPriority MinimumPriority = NotificationPriority.Low);

public enum NotificationDeliveryOutcome { Accepted, Suppressed }
