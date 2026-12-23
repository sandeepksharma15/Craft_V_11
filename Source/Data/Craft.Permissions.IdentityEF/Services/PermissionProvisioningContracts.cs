using Craft.Core.Results;

namespace Craft.Permissions;

public sealed record CatalogRoleChange(PermissionScope Scope, string Code, IReadOnlyList<string> Added, IReadOnlyList<string> Removed, string Change, bool? PreviousDelegable, bool? NextDelegable);

public sealed record CatalogPermissionChange(string Code, PermissionDefinition? Previous, PermissionDefinition? Next);

public sealed record PermissionCatalogPlan(string CurrentVersion, string TargetVersion, long Revision,
    IReadOnlyList<CatalogPermissionChange> PermissionChanges, IReadOnlyList<CatalogRoleChange> RoleChanges);

/// <summary>Trusted deployment/onboarding service. Never expose it directly through HTTP.</summary>
public interface IPermissionProvisioner<TUserKey, TTenantKey> where TUserKey : notnull where TTenantKey : notnull
{
    Task<PermissionCatalogPlan> PlanAsync(CancellationToken cancellationToken = default);

    Task<Result> ApplyAsync(PermissionCatalogPlan reviewedPlan, CancellationToken cancellationToken = default);

    Task<Result> AssignTenantRoleAsync(TUserKey userId, TTenantKey tenantId, string roleCode, CancellationToken cancellationToken = default);

    Task<Result> RevokeTenantRoleAsync(TUserKey userId, TTenantKey tenantId, string roleCode, CancellationToken cancellationToken = default);

    Task<Result> RevokeGlobalRoleAsync(TUserKey userId, PermissionScope scope, string roleCode, CancellationToken cancellationToken = default);

    Task<Result> AssignGlobalRoleAsync(TUserKey userId, PermissionScope scope, string roleCode, CancellationToken cancellationToken = default);
}
