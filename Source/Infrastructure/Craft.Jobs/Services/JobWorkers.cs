using Craft.Data;
using Craft.MultiTenant;
using Craft.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Craft.Jobs;

internal sealed class GlobalJobWorker<TContext>(IServiceScopeFactory scopes) : IJobWorker<TContext>
    where TContext : DbContext, ICraftDbContext
{
    public async Task<JobPollResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using AsyncServiceScope worker = scopes.CreateAsyncScope();
        IServiceProvider provider = worker.ServiceProvider;
        provider.GetRequiredService<IJobScope<TContext>>().Validate(provider.GetRequiredService<TContext>());

        OutboxDispatchResult result = await provider.GetRequiredService<IOutboxDispatcher<TContext>>().DispatchAsync(cancellationToken);
        return new JobPollResult(1, 0, 0, result);
    }
}

internal sealed class TenantJobWorker<TContext, TKey, TSource>(IServiceScopeFactory scopes,
    JobWorkerOptions options, ILogger<TenantJobWorker<TContext, TKey, TSource>> logger) : IJobWorker<TContext>
    where TContext : DbContext, ICraftDbContext
    where TKey : notnull
    where TSource : class, IJobTenantSource
{
    public async Task<JobPollResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using AsyncServiceScope sourceScope = scopes.CreateAsyncScope();
        IReadOnlyList<string> tenants = await sourceScope.ServiceProvider.GetRequiredService<TSource>()
            .GetTenantIdentifiersAsync(cancellationToken);

        if (tenants.Count > options.MaximumTenantsPerPoll || tenants.Any(identifier =>
            string.IsNullOrWhiteSpace(identifier) || identifier.Length > TenantInfo<TKey>.MaximumIdentifierLength))
            throw new InvalidOperationException("The job tenant source must return a valid bounded page.");

        int processed = 0;
        int skipped = 0;
        int failed = 0;
        OutboxDispatchResult delivery = new(0, 0, 0, 0);

        foreach (string identifier in tenants.Distinct(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using AsyncServiceScope worker = scopes.CreateAsyncScope();
                IServiceProvider provider = worker.ServiceProvider;
                TenantInfo<TKey>? tenant = await TenantJobScope<TContext, TKey>.FindActiveAsync(provider, identifier, cancellationToken);

                if (tenant is null)
                {
                    skipped++;
                    continue;
                }

                provider.GetRequiredService<ITenantContextInitializer<TKey>>().Establish(tenant);
                provider.GetRequiredService<IJobScope<TContext>>().Validate(provider.GetRequiredService<TContext>());

                OutboxDispatchResult result = await provider.GetRequiredService<IOutboxDispatcher<TContext>>().DispatchAsync(cancellationToken);
                delivery = new(delivery.Published + result.Published, delivery.Retried + result.Retried,
                    delivery.DeadLettered + result.DeadLettered, delivery.LeaseLost + result.LeaseLost);
                processed++;
            }
            catch (Exception exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                failed++;
                logger.LogWarning("Tenant job poll failed ({ExceptionType}).", exception.GetType().Name);
            }
        }

        return new JobPollResult(processed, skipped, failed, delivery);
    }
}
