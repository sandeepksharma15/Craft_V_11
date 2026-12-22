using Craft.Core.Abstractions;
using Craft.MultiTenant;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Http;

namespace Microsoft.Extensions.DependencyInjection;

public static class TenantServiceRegistration
{
    private sealed record HttpRegistration(Type KeyType, string ClaimType);

    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftMultiTenant<TKey>() where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(services);

            if (services.Any(descriptor => descriptor.ServiceType == typeof(ICurrentTenant<TKey>)
                    || descriptor.ServiceType == typeof(ITenantContextInitializer<TKey>))
                && !services.Any(descriptor => descriptor.ServiceType == typeof(TenantContext<TKey>)))
                throw new InvalidOperationException("Use either the Craft tenant scope or a custom tenant context, not both.");

            services.TryAddScoped<TenantContext<TKey>>();
            services.TryAddScoped<ICurrentTenant<TKey>>(provider => provider.GetRequiredService<TenantContext<TKey>>());
            services.TryAddScoped<ITenantContextInitializer<TKey>>(provider => provider.GetRequiredService<TenantContext<TKey>>());

            return services;
        }

        public IServiceCollection AddCraftMultiTenant()
        {
            services.AddCraftMultiTenant<KeyType>();
            services.TryAddScoped<ICurrentTenant, DefaultCurrentTenant>();

            return services;
        }

        public IServiceCollection AddCraftHttpTenancy<TKey>(string claimType) where TKey : notnull
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrWhiteSpace(claimType);

            HttpRegistration? existing = services.FirstOrDefault(descriptor => descriptor.ServiceType == typeof(HttpRegistration))
                ?.ImplementationInstance as HttpRegistration;
            if (existing is not null)
            {
                if (existing.KeyType != typeof(TKey) || existing.ClaimType != claimType)
                    throw new InvalidOperationException("An HTTP host can use only one configured tenant key and claim type.");

                return services;
            }

            services.AddCraftMultiTenant<TKey>();
            services.AddSingleton(new HttpRegistration(typeof(TKey), claimType));
            services.AddCraftAspNetCore();
            services.AddAuthorization(options => options.AddPolicy(RequireTenantAttribute.PolicyName, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http
                    && http.RequestServices.GetRequiredService<ICurrentTenant<TKey>>().IsAvailable)));
            services.TryAddSingleton<ITenantIdentifierSource>(new ClaimTenantIdentifierSource(claimType));

            return services;
        }

        public IServiceCollection AddCraftHttpTenancy(string claimType)
        {
            services.AddCraftMultiTenant();

            return services.AddCraftHttpTenancy<KeyType>(claimType);
        }
    }
}
