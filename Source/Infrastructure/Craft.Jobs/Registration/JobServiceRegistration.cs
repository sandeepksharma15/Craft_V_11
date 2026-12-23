using Craft.Data;
using Craft.Jobs;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class JobServiceRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftJobs<TContext>(Action<JobRegistrationBuilder<TContext>> configure, OutboxOptions? outbox = null)
            where TContext : DbContext, ICraftDbContext
            => services.AddCraftJobs<TContext, RejectUnknownPublisher>(configure, outbox);

        public IServiceCollection AddCraftJobs<TContext, TFallback>(Action<JobRegistrationBuilder<TContext>> configure,
            OutboxOptions? outbox = null)
            where TContext : DbContext, ICraftDbContext
            where TFallback : class, IOutboxPublisher
            => Register<TContext, GlobalJobScope<TContext>, TFallback>(services, configure, null, outbox);

        public IServiceCollection AddCraftTenantJobs<TContext>(Action<JobRegistrationBuilder<TContext>> configure,
            OutboxOptions? outbox = null)
            where TContext : DbContext, ICraftDbContext
            => services.AddCraftTenantJobs<TContext, KeyType>(configure, outbox);

        public IServiceCollection AddCraftTenantJobs<TContext, TKey>(Action<JobRegistrationBuilder<TContext>> configure,
            OutboxOptions? outbox = null)
            where TContext : DbContext, ICraftDbContext
            where TKey : notnull
            => services.AddCraftTenantJobs<TContext, TKey, RejectUnknownPublisher>(configure, outbox);

        public IServiceCollection AddCraftTenantJobs<TContext, TKey, TFallback>(Action<JobRegistrationBuilder<TContext>> configure,
            OutboxOptions? outbox = null)
            where TContext : DbContext, ICraftDbContext
            where TKey : notnull
            where TFallback : class, IOutboxPublisher
            => Register<TContext, TenantJobScope<TContext, TKey>, TFallback>(services, configure, typeof(TKey), outbox);
    }

    private static IServiceCollection Register<TContext, TScope, TFallback>(IServiceCollection services,
        Action<JobRegistrationBuilder<TContext>> configure, Type? tenantKeyType, OutboxOptions? outbox)
        where TContext : DbContext, ICraftDbContext
        where TScope : class, IJobScope<TContext>
        where TFallback : class, IOutboxPublisher
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(JobRegistry<TContext>)
            || descriptor.ServiceType == typeof(IOutboxDispatcher<TContext>)))
            throw new InvalidOperationException("Register jobs instead of a separate outbox dispatcher for the same context; use the fallback publisher overload.");

        JobRegistrationBuilder<TContext> builder = new();
        configure(builder);
        JobRegistry<TContext> registry = builder.Build(tenantKeyType);

        services.AddCraftOutbox<TContext, JobPublisher<TContext, TFallback>>(outbox);
        services.AddSingleton(registry);
        services.AddScoped<IJobScope<TContext>, TScope>();
        services.TryAddScoped<TFallback>();
        services.AddScoped<IJobScheduler<TContext>>(provider => new JobScheduler<TContext>(
            provider.GetRequiredService<TContext>(), registry, provider.GetRequiredService<IJobScope<TContext>>(),
            provider.GetService<TimeProvider>() ?? TimeProvider.System));

        foreach (JobRegistration job in registry.Registrations)
            services.TryAddScoped(job.HandlerType);

        return services;
    }
}
