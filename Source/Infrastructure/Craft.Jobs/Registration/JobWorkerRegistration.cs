using Craft.Data;
using Craft.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

public static class JobWorkerRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftJobWorker<TContext>(JobWorkerOptions? options = null, bool runHosted = true)
            where TContext : DbContext, ICraftDbContext
        {
            JobWorkerOptions settings = Validate<TContext>(services, null, options);
            services.AddSingleton<IJobWorker<TContext>, GlobalJobWorker<TContext>>();

            return AddHostedWorker<TContext>(services, settings, runHosted);
        }

        public IServiceCollection AddCraftTenantJobWorker<TContext, TSource>(JobWorkerOptions? options = null, bool runHosted = true)
            where TContext : DbContext, ICraftDbContext
            where TSource : class, IJobTenantSource
            => services.AddCraftTenantJobWorker<TContext, KeyType, TSource>(options, runHosted);

        public IServiceCollection AddCraftTenantJobWorker<TContext, TKey, TSource>(JobWorkerOptions? options = null, bool runHosted = true)
            where TContext : DbContext, ICraftDbContext
            where TKey : notnull
            where TSource : class, IJobTenantSource
        {
            JobWorkerOptions settings = Validate<TContext>(services, typeof(TKey), options);
            services.TryAddScoped<TSource>();
            services.AddSingleton<IJobWorker<TContext>>(provider => new TenantJobWorker<TContext, TKey, TSource>(
                provider.GetRequiredService<IServiceScopeFactory>(), settings,
                provider.GetRequiredService<ILogger<TenantJobWorker<TContext, TKey, TSource>>>()));

            return AddHostedWorker<TContext>(services, settings, runHosted);
        }
    }

    private static JobWorkerOptions Validate<TContext>(IServiceCollection services, Type? tenantKeyType, JobWorkerOptions? options)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        JobWorkerOptions settings = options ?? new();
        settings.Validate();

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IJobWorker<TContext>)))
            throw new InvalidOperationException("Register one job worker per context.");

        if (services.SingleOrDefault(descriptor => descriptor.ServiceType == typeof(JobRegistry<TContext>))?.ImplementationInstance
                is not JobRegistry<TContext> registry || registry.TenantKeyType != tenantKeyType)
            throw new InvalidOperationException("Register jobs with the global or matching tenant key before registering the worker.");

        return settings;
    }

    private static IServiceCollection AddHostedWorker<TContext>(IServiceCollection services, JobWorkerOptions settings, bool runHosted)
        where TContext : DbContext
    {
        if (runHosted)
        {
            services.AddSingleton(new JobWorkerConfiguration<TContext>(settings));
            services.AddSingleton<IHostedService>(provider => new JobHostedWorker<TContext>(
                provider.GetRequiredService<IJobWorker<TContext>>(), provider.GetRequiredService<JobWorkerConfiguration<TContext>>(),
                provider.GetService<TimeProvider>() ?? TimeProvider.System, provider.GetRequiredService<ILogger<JobHostedWorker<TContext>>>()));
        }

        return services;
    }
}
