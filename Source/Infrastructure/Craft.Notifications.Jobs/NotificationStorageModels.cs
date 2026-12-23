namespace Craft.Notifications;

public sealed record NotificationItem(Guid Id, string Category, string Title, string Message, NotificationType Type,
    NotificationPriority Priority, DateTime CreatedOnUtc, DateTime? ReadOnUtc);

internal sealed class NotificationRecord
{
    public Guid Id { get; set; }
    public Guid DeliveryId { get; set; }
    public string Partition { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Category { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public NotificationType Type { get; set; }
    public NotificationPriority Priority { get; set; }
    public DateTime CreatedOnUtc { get; set; }
    public DateTime? ReadOnUtc { get; set; }
    public DateTime? DismissedOnUtc { get; set; }
}

internal sealed class NotificationPreferenceRecord
{
    public string Partition { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Category { get; set; } = "";
    public NotificationChannel EnabledChannels { get; set; }
    public NotificationPriority MinimumPriority { get; set; }
}
