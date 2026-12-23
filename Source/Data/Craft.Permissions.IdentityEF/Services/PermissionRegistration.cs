using Craft.Identity.Models;
using Craft.IdentityEF.Security;
using Craft.Permissions;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class PermissionRegistration
{
    public static IServiceCollection AddCraftPermissions<TContext>(this IServiceCollection services, PermissionCatalog catalog,
        PermissionScope defaultScope = PermissionScope.Tenant) where TContext : CraftSecurityDbContext
        => services.AddCraftPermissions<TContext, CraftUser, CraftRole, KeyType, KeyType>(catalog, defaultScope);

    public static IServiceCollection AddCraftPermissions<TContext, TUserKey, TTenantKey>(this IServiceCollection services,
        PermissionCatalog catalog, PermissionScope defaultScope = PermissionScope.Tenant)
        where TContext : CraftSecurityDbContext<CraftUser<TUserKey>, CraftRole<TUserKey>, TUserKey, TTenantKey>
        where TUserKey : notnull, IEquatable<TUserKey>
        where TTenantKey : notnull
        => services.AddCraftPermissions<TContext, CraftUser<TUserKey>, CraftRole<TUserKey>, TUserKey, TTenantKey>(catalog, defaultScope);

    public static IServiceCollection AddCraftPermissions<TContext, TUser, TRole, TUserKey, TTenantKey>(this IServiceCollection services,
        PermissionCatalog catalog, PermissionScope defaultScope = PermissionScope.Tenant)
        where TContext : CraftSecurityDbContext<TUser, TRole, TUserKey, TTenantKey>
        where TUser : CraftUser<TUserKey>
        where TRole : CraftRole<TUserKey>
        where TUserKey : notnull, IEquatable<TUserKey>
        where TTenantKey : notnull
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(catalog);

        if (!PermissionCatalog.IsSingleScope(defaultScope) || !PermissionKeys.IsSupported<TUserKey>() || !PermissionKeys.IsSupported<TTenantKey>())
            throw new ArgumentException("Configure one explicit scope and supported user/tenant keys.");
        if (services.Any(item => item.ServiceType == typeof(PermissionCatalog) || item.ServiceType == typeof(IPermissionEvaluator)
            || item.ServiceType == typeof(IPermissionAdministration<TUserKey>) || item.ServiceType == typeof(IPermissionProvisioner<TUserKey, TTenantKey>)))
            throw new InvalidOperationException("Register one permission catalog and store per host.");

        services.AddSingleton(catalog);
        services.AddSingleton(new PermissionSettings(defaultScope));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<PermissionStore<TContext, TUser, TUserKey, TTenantKey>>();
        services.AddScoped<IPermissionEvaluator, PermissionEvaluator<TContext, TUser, TUserKey, TTenantKey>>();
        services.AddScoped<IPermissionAdministration<TUserKey>, PermissionAdministration<TContext, TUser, TUserKey, TTenantKey>>();
        services.AddSingleton<IPermissionProvisioner<TUserKey, TTenantKey>, PermissionProvisioner<TContext, TUser, TUserKey, TTenantKey>>();
        return services;
    }
}
