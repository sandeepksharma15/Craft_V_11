using Craft.Data;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static class OutboxRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftOutbox<TContext, TPublisher>(OutboxOptions? options = null)
            where TContext : DbContext, ICraftDbContext
            where TPublisher : class, IOutboxPublisher
        {
            ArgumentNullException.ThrowIfNull(services);
            options ??= new OutboxOptions();
            options.Validate();

            if (services.Any(descriptor => descriptor.ServiceType == typeof(IOutboxDispatcher<TContext>)))
                throw new InvalidOperationException("Register one outbox dispatcher per context.");

            services.TryAddScoped<TPublisher>();
            services.AddScoped<IOutboxDispatcher<TContext>>(provider => new OutboxDispatcher<TContext>(
                provider.GetRequiredService<TContext>(), provider.GetRequiredService<TPublisher>(),
                provider.GetService<TimeProvider>() ?? TimeProvider.System,
                provider.GetRequiredService<ILogger<OutboxDispatcher<TContext>>>(), options));

            return services;
        }
    }
}
