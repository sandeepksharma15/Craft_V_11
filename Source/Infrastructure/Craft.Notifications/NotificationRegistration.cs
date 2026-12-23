using Craft.Notifications;

namespace Microsoft.Extensions.DependencyInjection;

public static class NotificationRegistration
{
    public static IServiceCollection AddCraftNotifications<TKey>(this IServiceCollection services, Action<NotificationChannelBuilder<TKey>> configure)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        if (!NotificationValidation.IsSupportedKey<TKey>())
            throw new NotSupportedException("Notification keys must be int, long, Guid or string.");
        if (services.Any(descriptor => descriptor.ServiceType == typeof(INotificationService<TKey>)))
            throw new InvalidOperationException("Register notification channels once for each recipient key type.");

        NotificationChannelBuilder<TKey> builder = new();
        configure(builder);
        if (builder.Providers.Count == 0)
            throw new InvalidOperationException("Register at least one notification channel.");
        NotificationChannel channels = NotificationChannel.None;
        foreach ((NotificationChannel channel, Type provider) in builder.Providers)
        {
            services.AddKeyedScoped(typeof(INotificationChannel<TKey>), channel, provider);
            channels |= channel;
        }
        services.AddScoped<INotificationService<TKey>>(provider => new NotificationService<TKey>(provider, channels,
            provider.GetService<INotificationPreferenceReader<TKey>>()));
        return services;
    }

    public static IServiceCollection AddCraftNotifications(this IServiceCollection services, Action<NotificationChannelBuilder<KeyType>> configure)
        => services.AddCraftNotifications<KeyType>(configure);
}
