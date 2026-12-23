using System.Buffers.Text;
using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Craft.Permissions;

public sealed class PermissionCatalog
{
    #region Fields

    public const int MaximumPermissions = 16384;

    public const string ManageRoles = "craft.roles.manage";

    public const string AssignRoles = "craft.roles.assign";

    private readonly FrozenDictionary<string, int> _positions;

    #endregion

    #region Constructors

    public PermissionCatalog(IEnumerable<PermissionDefinition> definitions,
        IEnumerable<ApplicationRoleDefinition>? roles = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        PermissionDefinition[] permissions = definitions.Take(MaximumPermissions + 1).ToArray();
        if (permissions.Length > MaximumPermissions - 2)
            throw new ArgumentException("Too many permission definitions.", nameof(definitions));

        permissions = [.. permissions,
            new(ManageRoles, "Manage roles", "Security", PermissionScope.Application | PermissionScope.Tenant | PermissionScope.Platform, false),
            new(AssignRoles, "Assign roles", "Security", PermissionScope.Application | PermissionScope.Tenant | PermissionScope.Platform, false)];

        if (permissions.Any(p => p is null || !IsCode(p.Code) || !IsName(p.Name)
            || (p.Group is not null && !IsName(p.Group)) || p.Scopes == PermissionScope.None
            || (p.Scopes & ~(PermissionScope.Application | PermissionScope.Tenant | PermissionScope.Platform)) != 0)
            || permissions.Select(p => p.Code).Distinct(StringComparer.Ordinal).Count() != permissions.Length)
            throw new ArgumentException("Invalid or duplicate permission definitions.", nameof(definitions));

        PermissionDefinition[] ordered = [.. permissions.OrderBy(p => p.Code, StringComparer.Ordinal)];
        Definitions = Array.AsReadOnly(ordered);
        ByCode = ordered.ToFrozenDictionary(p => p.Code, StringComparer.Ordinal);
        _positions = ordered.Select((p, i) => (p.Code, Index: i)).ToFrozenDictionary(p => p.Code, p => p.Index, StringComparer.Ordinal);

        ApplicationRoleDefinition[] declaredRoles = (roles ?? []).Take(4097).ToArray();
        if (declaredRoles.Length > 4096
            || declaredRoles.Any(role => role is null || !IsCode(role.Code) || role.Code.StartsWith("tenant.", StringComparison.Ordinal)
                || !IsName(role.Name) || !IsSingleScope(role.Scope) || role.Permissions is null
                || role.Permissions.Count > MaximumPermissions
                || role.Permissions.Any(code => code is null || !ByCode.TryGetValue(code, out PermissionDefinition? p) || !p.Scopes.HasFlag(role.Scope))
                || role.Permissions.Distinct(StringComparer.Ordinal).Count() != role.Permissions.Count)
            || declaredRoles.Select(role => (role.Scope, role.Code)).Distinct().Count() != declaredRoles.Length)
            throw new ArgumentException("Invalid or duplicate application role definitions.", nameof(roles));

        Roles = Array.AsReadOnly(declaredRoles.OrderBy(role => role.Scope).ThenBy(role => role.Code, StringComparer.Ordinal)
            .Select(role => role with { Permissions = Array.AsReadOnly(role.Permissions.Order(StringComparer.Ordinal).ToArray()) }).ToArray());
        WireVersion = Base64Url.EncodeToString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Definitions)));
        Version = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Definitions, Roles })));
    }

    #endregion

    #region Properties

    public IReadOnlyList<PermissionDefinition> Definitions { get; }

    public IReadOnlyDictionary<string, PermissionDefinition> ByCode { get; }

    public IReadOnlyList<ApplicationRoleDefinition> Roles { get; }

    public string Version { get; }

    public string WireVersion { get; }

    #endregion

    #region Methods

    public static bool IsCode(string? code)
        => code is { Length: > 0 and <= 128 } && code[0] is >= 'a' and <= 'z'
            && code[^1] != '.' && !code.Contains("..", StringComparison.Ordinal)
            && code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_');

    public static bool IsName(string? name)
        => !string.IsNullOrWhiteSpace(name) && name.Length <= 200 && !name.Any(char.IsControl);

    public static bool IsSingleScope(PermissionScope scope)
        => scope is PermissionScope.Application or PermissionScope.Tenant or PermissionScope.Platform;

    public PermissionSnapshot Snapshot(PermissionScope scope, string revision, IEnumerable<string> granted)
    {
        if (!IsSingleScope(scope))
            throw new ArgumentOutOfRangeException(nameof(scope));
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        ArgumentNullException.ThrowIfNull(granted);

        byte[] bits = new byte[(_positions.Count + 7) / 8];
        foreach (string code in granted)
        {
            if (code is null || !ByCode.TryGetValue(code, out PermissionDefinition? definition) || !definition.Scopes.HasFlag(scope))
                throw new ArgumentException("Unknown or incompatible permission.", nameof(granted));

            int position = _positions[code];
            bits[position / 8] |= (byte)(1 << (position % 8));
        }

        return new(WireVersion, scope, revision, Base64Url.EncodeToString(bits));
    }

    /// <summary>For UI decisions only. The server must resolve authoritative permissions independently.</summary>
    public bool HasPermission(PermissionSnapshot? snapshot, string code, PermissionScope scope)
    {
        if (snapshot is null || snapshot.Version != WireVersion || snapshot.Scope != scope || !IsSingleScope(scope)
            || code is null || !_positions.TryGetValue(code, out int index) || !ByCode[code].Scopes.HasFlag(scope))
            return false;

        int size = (_positions.Count + 7) / 8;
        if (snapshot.Bits is null || snapshot.Bits.Length != (size * 4 + 2) / 3
            || snapshot.Bits.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            return false;

        string data = snapshot.Bits.Replace('-', '+').Replace('_', '/');
        data = data.PadRight((data.Length + 3) / 4 * 4, '=');
        Span<byte> bits = stackalloc byte[size];
        if (!Convert.TryFromBase64String(data, bits, out int written) || written != size
            || (_positions.Count % 8 != 0 && (bits[^1] >> (_positions.Count % 8)) != 0)
            || Base64Url.EncodeToString(bits) != snapshot.Bits)
            return false;

        return (bits[index / 8] & (1 << (index % 8))) != 0;
    }

    #endregion
}

public sealed record PermissionSnapshot(
    [property: JsonPropertyName("v")] string Version,
    [property: JsonPropertyName("s")] PermissionScope Scope,
    [property: JsonPropertyName("r")] string Revision,
    [property: JsonPropertyName("p")] string Bits);
