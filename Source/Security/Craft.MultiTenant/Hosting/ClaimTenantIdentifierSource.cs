using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Craft.MultiTenant;

public sealed class ClaimTenantIdentifierSource : ITenantIdentifierSource
{
    private readonly string _claimType;

    public ClaimTenantIdentifierSource(string claimType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(claimType);
        _claimType = claimType;
    }

    public string? GetIdentifier(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        Claim[] claims = context.User.Identities.Where(identity => identity.IsAuthenticated)
            .SelectMany(identity => identity.FindAll(_claimType)).Take(2).ToArray();

        return claims.Length == 1 ? claims[0].Value : null;
    }
}
