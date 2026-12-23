using Craft.Core.Abstractions;
using Craft.Data;
using Craft.MultiTenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Jobs;

internal interface IJobScope<TContext> where TContext : DbContext, ICraftDbContext
{
    void Validate(TContext context);

    ValueTask<AsyncServiceScope> CreateAsync(TContext context, CancellationToken cancellationToken);
}

internal sealed class GlobalJobScope<TContext>(IServiceScopeFactory scopes) : IJobScope<TContext>
    where TContext : DbContext, ICraftDbContext
{
    public void Validate(TContext context)
    {
        if (context.Persistence.FindFeature<ITenantPersistenceFeature>() is not null)
            throw new InvalidOperationException("A tenant context requires tenant job registration.");
    }

    public ValueTask<AsyncServiceScope> CreateAsync(TContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Validate(context);
        return ValueTask.FromResult(scopes.CreateAsyncScope());
    }
}

internal sealed class TenantJobScope<TContext, TKey>(IServiceScopeFactory scopes, ICurrentTenant<TKey> current)
    : IJobScope<TContext>
    where TContext : DbContext, ICraftDbContext
    where TKey : notnull
{
    public void Validate(TContext context)
    {
        if (!current.IsAvailable || !current.TryGetId(out TKey? key) || string.IsNullOrWhiteSpace(current.Identifier)
            || context.Persistence.FindFeature<ITenantPersistenceFeature<TKey>>() is not { } feature
            || !EqualityComparer<TKey>.Default.Equals(feature.TenantId, key))
            throw new InvalidOperationException("Job scope must match the context's established tenant.");
    }

    public async ValueTask<AsyncServiceScope> CreateAsync(TContext context, CancellationToken cancellationToken)
    {
        Validate(context);
        TKey key = context.Persistence.FindFeature<ITenantPersistenceFeature<TKey>>()!.TenantId;
        AsyncServiceScope scope = scopes.CreateAsyncScope();

        try
        {
            TenantInfo<TKey>? tenant = await FindActiveAsync(scope.ServiceProvider, current.Identifier!, cancellationToken);
            if (tenant is null || !EqualityComparer<TKey>.Default.Equals(tenant.Id, key))
                throw new InvalidOperationException("The established job tenant is no longer authorized by the active directory.");

            scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<TKey>>().Establish(tenant);
            return scope;
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    internal static async ValueTask<TenantInfo<TKey>?> FindActiveAsync(IServiceProvider provider, string identifier,
        CancellationToken cancellationToken)
    {
        TenantInfo<TKey>? tenant = await provider.GetRequiredService<ITenantStore<TKey>>().FindAsync(identifier, cancellationToken);
        return tenant is { IsActive: true } && string.Equals(tenant.Identifier, identifier, StringComparison.Ordinal) ? tenant : null;
    }
}
