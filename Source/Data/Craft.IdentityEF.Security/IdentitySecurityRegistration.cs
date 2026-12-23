using Craft.Authentication;
using Craft.Identity.Models;
using Craft.Identity.Sessions;
using Craft.MultiTenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Craft.IdentityEF.Security;

public static class IdentitySecurityRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddCraftIdentitySecurity<TContext>(Action<DbContextOptionsBuilder> configureDatabase,
            Action<JwtOptions> configureJwt, Action<IdentitySessionOptions>? configureSessions = null)
            where TContext : CraftSecurityDbContext
            => services.AddCraftIdentitySecurity<TContext, CraftUser, CraftRole, KeyType, KeyType>(
                configureDatabase, configureJwt, configureSessions);

        public IServiceCollection AddCraftIdentitySecurity<TContext, TUser, TRole, TUserKey, TTenantKey>(
            Action<DbContextOptionsBuilder> configureDatabase, Action<JwtOptions> configureJwt,
            Action<IdentitySessionOptions>? configureSessions = null)
            where TContext : CraftSecurityDbContext<TUser, TRole, TUserKey, TTenantKey>
            where TUser : CraftUser<TUserKey>
            where TRole : CraftRole<TUserKey>
            where TUserKey : notnull, IEquatable<TUserKey>, IParsable<TUserKey>
            where TTenantKey : notnull
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configureDatabase);
            ArgumentNullException.ThrowIfNull(configureJwt);

            if (services.Any(descriptor => descriptor.ServiceType == typeof(JwtTokenService)
                || descriptor.ServiceType == typeof(TContext)
                || descriptor.ServiceType == typeof(IDbContextFactory<TContext>)
                || descriptor.ServiceType == typeof(DbContextOptions<TContext>)
                || descriptor.ServiceType == typeof(ITokenRevocationStore)
                || descriptor.ServiceType == typeof(ITokenPrincipalValidator)
                || descriptor.ServiceType == typeof(IRefreshSessionStore<TUserKey>)
                || descriptor.ServiceType == typeof(ITenantStore<TTenantKey>)
                || descriptor.ServiceType == typeof(ITenantAccessPolicy<TTenantKey>)))
                throw new InvalidOperationException("Register durable security once; do not mix with other token or tenant stores.");

            services.AddDbContextFactory<TContext>(configureDatabase);
            services.AddIdentityCore<TUser>().AddRoles<TRole>().AddEntityFrameworkStores<TContext>()
                .AddSignInManager().AddTokenProvider<AuthenticatorTokenProvider<TUser>>(TokenOptions.DefaultAuthenticatorProvider);
            services.AddCraftAuthentication(configureJwt);
            services.AddOptions<IdentitySessionOptions>().Configure(configureSessions ?? (_ => { }))
                .Validate(IdentitySessionOptions.IsValid, "Invalid session configuration.").ValidateOnStart();
            services.TryAddSingleton(TimeProvider.System);
            services.TryAddScoped<Craft.Core.Abstractions.ICurrentUser<TUserKey>, CurrentUser<TUserKey>>();

            services.AddSingleton<IdentityTenantStore<TContext, TUser, TRole, TUserKey, TTenantKey>>();
            services.AddSingleton<ITenantStore<TTenantKey>>(provider => provider.GetRequiredService<IdentityTenantStore<TContext, TUser, TRole, TUserKey, TTenantKey>>());
            services.AddSingleton<ITenantAccessPolicy<TTenantKey>>(provider => provider.GetRequiredService<IdentityTenantStore<TContext, TUser, TRole, TUserKey, TTenantKey>>());
            services.AddSingleton<EfRefreshSessionStore<TContext, TUser, TRole, TUserKey, TTenantKey>>();
            services.AddSingleton<IRefreshSessionStore<TUserKey>>(provider => provider.GetRequiredService<EfRefreshSessionStore<TContext, TUser, TRole, TUserKey, TTenantKey>>());
            services.AddSingleton<ITokenPrincipalValidator>(provider => provider.GetRequiredService<EfRefreshSessionStore<TContext, TUser, TRole, TUserKey, TTenantKey>>());
            services.AddSingleton<ITokenRevocationStore, EfTokenRevocationStore<TContext>>();
            services.AddSingleton<IIdentitySessions<TUserKey>, IdentitySessions<TUserKey, TTenantKey>>();

            services.AddSingleton<SecurityOperations<TContext, TUserKey>>();
            services.AddSingleton<ISecurityOperations>(provider => provider.GetRequiredService<SecurityOperations<TContext, TUserKey>>());
            services.AddSingleton<ISecurityRetention>(provider => provider.GetRequiredService<SecurityOperations<TContext, TUserKey>>());
            services.AddScoped<ISecurityLifecycle, SecurityLifecycle<TUser, TUserKey>>();
            SecurityEndpoints.AddSecurityRateLimits(services);

            return services;
        }
    }
}
