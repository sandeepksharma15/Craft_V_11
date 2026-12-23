using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Craft.Core.Abstractions;

namespace Craft.Permissions;

internal sealed record PermissionScopeContext<TTenantKey>(PermissionScope Scope, TTenantKey TenantId, string Partition)
    where TTenantKey : notnull
{
    public static PermissionScopeContext<TTenantKey> Tenant(TTenantKey key)
        => new(PermissionScope.Tenant, key, "t:" + PermissionKeys.Hash(key));

    public static PermissionScopeContext<TTenantKey> Global(PermissionScope scope)
        => scope is PermissionScope.Application or PermissionScope.Platform
            ? new(scope, default!, scope == PermissionScope.Application ? "application" : "platform")
            : throw new ArgumentOutOfRangeException(nameof(scope));

    public static PermissionScopeContext<TTenantKey>? Resolve(PermissionScope scope, ICurrentTenant<TTenantKey>? tenant)
    {
        if (scope == PermissionScope.Tenant)
            return tenant is not null && tenant.IsAvailable && tenant.TryGetId(out TTenantKey? key) && PermissionKeys.IsValid(key)
                ? Tenant(key) : null;

        return tenant?.IsAvailable != true && scope is PermissionScope.Application or PermissionScope.Platform
            ? Global(scope) : null;
    }
}

internal static class PermissionKeys
{
    internal static bool IsSupported<TKey>()
        => typeof(TKey) == typeof(int) || typeof(TKey) == typeof(long) || typeof(TKey) == typeof(Guid) || typeof(TKey) == typeof(string);

    internal static bool IsValid<TKey>(TKey key)
    {
        if (!IsSupported<TKey>() || EqualityComparer<TKey>.Default.Equals(key, default))
            return false;
        if (key is not string text)
            return true;
        if (text.Length > 256 || string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl))
            return false;
        try
        {
            _ = new UTF8Encoding(false, true).GetByteCount(text);
            return true;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    internal static string Hash<TKey>(TKey key)
    {
        if (!IsValid(key))
            throw new ArgumentException("Invalid authorization key.", nameof(key));
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Type = typeof(TKey).FullName, Key = key })));
    }
}
