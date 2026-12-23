namespace Craft.Permissions;

[Flags]
public enum PermissionScope
{
    None = 0,
    Application = 1,
    Tenant = 2,
    Platform = 4
}

public sealed record PermissionDefinition(string Code, string Name, string? Group = null,
    PermissionScope Scopes = PermissionScope.Application | PermissionScope.Tenant, bool Delegable = true);

public sealed record ApplicationRoleDefinition(string Code, string Name, PermissionScope Scope,
    IReadOnlyList<string> Permissions, bool Delegable = false);

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class PermissionResourceAttribute(string resource, params string[] actions) : Attribute
{
    public string Resource { get; } = resource;

    public string[] Actions { get; } = actions;

    public string? Group { get; init; }

    public PermissionScope Scopes { get; init; } = PermissionScope.Application | PermissionScope.Tenant;

    public bool Delegable { get; init; } = true;
}
