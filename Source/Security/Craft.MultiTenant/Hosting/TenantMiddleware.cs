using Craft.AspNetCore.Results;
using Craft.Core.Abstractions;
using Craft.Core.Results;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.MultiTenant;

internal sealed class TenantMiddleware<TKey>(RequestDelegate next) where TKey : notnull
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequireTenantAttribute>() is null)
        {
            await next(context);
            return;
        }

        if (!context.User.Identities.Any(identity => identity.IsAuthenticated))
        {
            await context.ChallengeAsync();
            return;
        }

        CancellationToken cancellationToken = context.RequestAborted;
        cancellationToken.ThrowIfCancellationRequested();

        IServiceProvider services = context.RequestServices;
        string? identifier = services.GetRequiredService<ITenantIdentifierSource>().GetIdentifier(context);

        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > TenantInfo<TKey>.MaximumIdentifierLength)
        {
            await DenyAsync(context);
            return;
        }

        TenantInfo<TKey>? tenant = await services.GetRequiredService<ITenantStore<TKey>>()
            .FindAsync(identifier, cancellationToken);

        if (tenant is null || !tenant.IsActive
            || !await services.GetRequiredService<ITenantAccessPolicy<TKey>>()
                .CanAccessAsync(context.User, tenant, cancellationToken))
        {
            await DenyAsync(context);
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        ITenantContextInitializer<TKey> initializer = services.GetRequiredService<ITenantContextInitializer<TKey>>();
        if (!ReferenceEquals(initializer, services.GetRequiredService<ICurrentTenant<TKey>>()))
            throw new InvalidOperationException("The tenant reader and initializer must share the same scope.");

        initializer.Establish(tenant);
        await next(context);
    }

    private static Task DenyAsync(HttpContext context)
        => Result.Failure(new Error("tenant.unavailable", "Tenant access is unavailable.", ErrorKind.Forbidden))
            .ToHttpResult().ExecuteAsync(context);
}
