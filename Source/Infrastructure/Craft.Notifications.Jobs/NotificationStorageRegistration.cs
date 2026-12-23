using Craft.Core.Abstractions;
using Craft.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Craft.Notifications;

public static class NotificationStorageRegistration
{
    extension(CraftDataBuilder builder)
    {
        public CraftDataBuilder UseNotifications() => builder.AddFeature(_ => new NotificationFeature());

        public CraftDataBuilder UseTenantNotifications<TKey>() where TKey : notnull
            => builder.AddFeature(services => NotificationFeature.ForTenant(services.GetRequiredService<ICurrentTenant<TKey>>()));

        public CraftDataBuilder UseTenantNotifications() => builder.UseTenantNotifications<KeyType>();
    }

    public static NotificationChannelBuilder<KeyType> AddInApp<TContext>(this NotificationChannelBuilder<KeyType> channels) where TContext : DbContext
        => channels.Add<InAppNotificationChannel<TContext, KeyType>>(NotificationChannel.InApp);

    public static NotificationChannelBuilder<TKey> AddInApp<TContext, TKey>(this NotificationChannelBuilder<TKey> channels)
        where TContext : DbContext where TKey : notnull
        => channels.Add<InAppNotificationChannel<TContext, TKey>>(NotificationChannel.InApp);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftNotificationStorage<TContext, TKey>() where TContext : DbContext where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(services);
            if (services.Any(item => item.ServiceType == typeof(INotificationInbox<TKey>)
                || item.ServiceType == typeof(INotificationPreferenceReader<TKey>) || item.ServiceType == typeof(INotificationPreferences<TKey>)))
                throw new InvalidOperationException("Register one notification storage and preference source per recipient key type.");
            services.TryAddSingleton(TimeProvider.System);
            services.AddScoped<INotificationInbox<TKey>, NotificationInbox<TContext, TKey>>();
            services.AddScoped<NotificationPreferences<TContext, TKey>>();
            services.AddScoped<INotificationPreferences<TKey>>(provider => provider.GetRequiredService<NotificationPreferences<TContext, TKey>>());
            services.AddScoped<INotificationPreferenceReader<TKey>>(provider => provider.GetRequiredService<NotificationPreferences<TContext, TKey>>());
            return services;
        }

        public IServiceCollection AddCraftNotificationStorage<TContext>() where TContext : DbContext
            => services.AddCraftNotificationStorage<TContext, KeyType>();
    }
}
