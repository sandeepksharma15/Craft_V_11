using System.Globalization;
using System.Security.Claims;
using Craft.Identity.Models;

namespace Craft.IdentityEF.Security;

internal static class SecurityIdentity
{
    public static bool IsValidKey<TKey>(TKey key) where TKey : notnull
        => !EqualityComparer<TKey>.Default.Equals(key, default) && (key is not string text || !string.IsNullOrWhiteSpace(text));

    public static bool IsActive<TKey>(CraftUser<TKey>? user, DateTimeOffset now) where TKey : notnull, IEquatable<TKey>
        => user is { IsActive: true, IsDeleted: false }
            && !string.IsNullOrWhiteSpace(user.SecurityStamp)
            && (!user.LockoutEnabled || user.LockoutEnd <= now || user.LockoutEnd is null);

    public static bool TryGetUserId<TKey>(ClaimsPrincipal principal, out TKey id) where TKey : notnull, IParsable<TKey>
    {
        string[] ids = principal.Identities.Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.Claims)
            .Where(claim => claim.Type is "sub" or ClaimTypes.NameIdentifier)
            .Select(claim => claim.Value).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 1 && TKey.TryParse(ids[0], CultureInfo.InvariantCulture, out TKey? parsed) && IsValidKey(parsed))
        {
            id = parsed;
            return true;
        }

        id = default!;
        return false;
    }

    public static bool TryGetFamily(ClaimsPrincipal principal, out Guid id)
    {
        Claim[] claims = principal.Identities.Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.FindAll("sid")).ToArray();
        id = default;

        return claims.Length == 1 && Guid.TryParseExact(claims[0].Value, "N", out id) && id != Guid.Empty;
    }

    public static bool IsHash(string? value)
        => value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');
}
