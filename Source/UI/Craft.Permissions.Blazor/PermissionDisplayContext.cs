namespace Craft.Permissions.Blazor;

/// <summary>A point-in-time UI hint. Never use this context to authorize a request.</summary>
public sealed record PermissionDisplayContext(PermissionCatalog Catalog, PermissionScope Scope, PermissionSnapshot? Snapshot)
{
    public bool CanShow(string code) => Catalog.HasPermission(Snapshot, code, Scope);

    /// <summary>Specify one code or a nonempty set of alternative codes, never both.</summary>
    public bool CanShow(string? code, IReadOnlyList<string>? anyOf)
        => code is not null && anyOf is null
            ? CanShow(code)
            : code is null && anyOf is { Count: > 0 } && anyOf.All(PermissionCatalog.IsCode)
                && anyOf.Any(CanShow);
}
