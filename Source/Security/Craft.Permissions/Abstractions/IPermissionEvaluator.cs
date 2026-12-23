using System.Collections.Frozen;

namespace Craft.Permissions;

public sealed class PermissionAccess
{
    public PermissionAccess(PermissionScope scope, string revision, IEnumerable<string> permissions, IEnumerable<string> roles)
    {
        Scope = scope;
        Revision = revision;
        Permissions = permissions.ToFrozenSet(StringComparer.Ordinal);
        Roles = roles.ToFrozenSet(StringComparer.Ordinal);
    }

    public PermissionScope Scope { get; }

    public string Revision { get; }

    public IReadOnlySet<string> Permissions { get; }

    public IReadOnlySet<string> Roles { get; }
}

public interface IPermissionEvaluator
{
    /// <summary>Resolve current authoritative access. None selects the explicitly configured default scope, never a fallback from a missing tenant.</summary>
    Task<PermissionAccess?> GetAccessAsync(PermissionScope scope = PermissionScope.None, CancellationToken cancellationToken = default);

    async Task<bool> CanAsync(string permission, PermissionScope scope = PermissionScope.None, CancellationToken cancellationToken = default)
        => (await GetAccessAsync(scope, cancellationToken))?.Permissions.Contains(permission) == true;

    async Task<bool> HasRoleAsync(string role, PermissionScope scope = PermissionScope.None, CancellationToken cancellationToken = default)
        => (await GetAccessAsync(scope, cancellationToken))?.Roles.Contains(role) == true;
}
