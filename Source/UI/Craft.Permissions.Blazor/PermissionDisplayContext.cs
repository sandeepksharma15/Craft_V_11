namespace Craft.Permissions.Blazor;

/// <summary>A point-in-time UI hint. Never use this context to authorize a request.</summary>
public sealed record PermissionDisplayContext(PermissionCatalog Catalog, PermissionScope Scope, PermissionSnapshot? Snapshot)
{
    public bool CanShow(string code) => Catalog.HasPermission(Snapshot, code, Scope);
}
