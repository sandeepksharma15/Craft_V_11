namespace Craft.Permissions;

internal sealed class AuthorizationState
{
    public int Id { get; set; }

    public string CatalogVersion { get; set; } = "";

    public long Revision { get; set; }
}

internal sealed class ScopeRevision
{
    public string Partition { get; set; } = "";

    public long Revision { get; set; }
}

internal sealed class PermissionRecord
{
    public string Code { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Group { get; set; }

    public PermissionScope Scopes { get; set; }

    public bool Delegable { get; set; }

    public bool IsActive { get; set; }
}

internal sealed class RoleRecord
{
    public Guid Id { get; set; }

    public string Code { get; set; } = "";

    public string Name { get; set; } = "";

    public PermissionScope Scope { get; set; }

    public string Owner { get; set; } = "";

    public bool IsCustom { get; set; }

    public bool Delegable { get; set; }

    public bool IsActive { get; set; }
}

internal sealed class RoleGrant
{
    public Guid RoleId { get; set; }

    public string Code { get; set; } = "";
}

internal sealed class TenantRoleAssignment<TUserKey, TTenantKey>
    where TUserKey : notnull where TTenantKey : notnull
{
    public TUserKey UserId { get; set; } = default!;

    public TTenantKey TenantId { get; set; } = default!;

    public Guid RoleId { get; set; }

    public Guid MembershipEpoch { get; set; }
}

internal sealed class GlobalRoleAssignment<TUserKey> where TUserKey : notnull
{
    public TUserKey UserId { get; set; } = default!;

    public PermissionScope Scope { get; set; }

    public Guid RoleId { get; set; }
}

internal sealed class AuthorizationAudit
{
    public Guid Id { get; set; }

    public long OccurredAtUtcTicks { get; set; }

    public string Actor { get; set; } = "";

    public string Partition { get; set; } = "";

    public string Operation { get; set; } = "";

    public string Target { get; set; } = "";

    public string Details { get; set; } = "";
}
