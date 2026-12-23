using Craft.Jobs;
using Craft.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class NotificationJobRegistration
{
    public static JobRegistrationBuilder<TContext> AddNotificationDelivery<TContext, TKey>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext where TKey : notnull
        => jobs.Add<NotificationDeliveryJob<TKey>, NotificationDelivery<TKey>>("notifications.deliver.v1");

    public static JobRegistrationBuilder<TContext> AddNotificationDelivery<TContext>(this JobRegistrationBuilder<TContext> jobs)
        where TContext : DbContext
        => jobs.AddNotificationDelivery<TContext, KeyType>();

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftNotificationQueue<TContext, TKey>() where TContext : DbContext where TKey : notnull
        {
            services.TryAddScoped<INotificationQueue<TContext, TKey>, NotificationQueue<TContext, TKey>>();
            return services;
        }

        public IServiceCollection AddCraftNotificationQueue<TContext>() where TContext : DbContext
            => services.AddCraftNotificationQueue<TContext, KeyType>();
    }
}
