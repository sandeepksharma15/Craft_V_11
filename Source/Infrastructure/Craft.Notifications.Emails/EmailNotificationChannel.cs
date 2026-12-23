using Craft.Emails;

namespace Craft.Notifications;

public interface INotificationEmailRecipient<TKey> where TKey : notnull
{
    /// <summary>Resolve the recipient's verified address in the trusted delivery scope; return null when unavailable.</summary>
    Task<string?> FindAddressAsync(TKey recipientId, CancellationToken cancellationToken = default);
}

public sealed class EmailNotificationChannel<TKey>(INotificationEmailRecipient<TKey> recipients, IMailService mail)
    : INotificationChannel<TKey> where TKey : notnull
{
    public async Task DeliverAsync(NotificationDelivery<TKey> delivery, CancellationToken cancellationToken = default)
    {
        if (delivery.Channel != NotificationChannel.Email)
            throw new InvalidOperationException("Email notification channel received an incompatible delivery.");
        string? address = await recipients.FindAddressAsync(delivery.Request.RecipientId, cancellationToken);
        if (string.IsNullOrWhiteSpace(address)
            || (await mail.SendAsync(new MailRequest([address], delivery.Request.Title) { TextBody = delivery.Request.Message },
                delivery.DeliveryId, cancellationToken)).IsFailure)
            throw new InvalidOperationException("Notification email was not accepted.");
    }
}

public static class EmailNotificationRegistration
{
    public static NotificationChannelBuilder<TKey> AddEmail<TKey>(this NotificationChannelBuilder<TKey> channels) where TKey : notnull
        => channels.Add<EmailNotificationChannel<TKey>>(NotificationChannel.Email);
}
