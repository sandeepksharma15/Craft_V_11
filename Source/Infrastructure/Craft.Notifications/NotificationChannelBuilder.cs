using Microsoft.Extensions.DependencyInjection;

namespace Craft.Notifications;

public sealed class NotificationChannelBuilder<TKey> where TKey : notnull
{
    internal Dictionary<NotificationChannel, Type> Providers { get; } = [];

    public NotificationChannelBuilder<TKey> Add<TProvider>(NotificationChannel channel) where TProvider : class, INotificationChannel<TKey>
    {
        if (!NotificationValidation.IsSingleChannel(channel))
            throw new ArgumentOutOfRangeException(nameof(channel));
        if (!Providers.TryAdd(channel, typeof(TProvider)))
            throw new InvalidOperationException("Register exactly one provider for each notification channel.");
        return this;
    }
}
