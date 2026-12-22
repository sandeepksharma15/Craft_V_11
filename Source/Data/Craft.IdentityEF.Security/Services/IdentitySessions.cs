using System.Globalization;
using System.Security.Claims;
using Craft.Authentication;
using Craft.Identity.Sessions;
using Craft.MultiTenant;
using Microsoft.Extensions.Options;

namespace Craft.IdentityEF.Security;

public interface IIdentitySessions<TKey> where TKey : notnull
{
    /// <summary>Only call after the host's full sign-in policy, including MFA when required, has succeeded.</summary>
    Task<IssuedIdentitySession?> StartAsync(TKey verifiedUserId, string verifiedSecurityStamp,
        string? tenantIdentifier = null, CancellationToken cancellationToken = default);

    Task<IssuedIdentitySession?> RotateAsync(string refreshToken, string? tenantIdentifier = null, CancellationToken cancellationToken = default);

    Task RevokeAsync(ClaimsPrincipal verifiedPrincipal, CancellationToken cancellationToken = default);
}

internal sealed class IdentitySessions<TUserKey, TTenantKey>(
    IRefreshSessionStore<TUserKey> store, ITenantStore<TTenantKey> tenants, ITenantAccessPolicy<TTenantKey> membership,
    ITokenPrincipalValidator validator, JwtTokenService jwt, IOptions<IdentitySessionOptions> options, TimeProvider clock)
    : IIdentitySessions<TUserKey>
    where TUserKey : notnull, IParsable<TUserKey>
    where TTenantKey : notnull
{
    #region Methods

    public async Task<IssuedIdentitySession?> StartAsync(TUserKey verifiedUserId, string verifiedSecurityStamp,
        string? tenantIdentifier = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifiedSecurityStamp);
        if (!SecurityIdentity.IsValidKey(verifiedUserId))
            throw new ArgumentException("A verified account ID is required.", nameof(verifiedUserId));

        string subject = Subject(verifiedUserId);
        if (!await CanSelectTenantAsync(subject, tenantIdentifier, cancellationToken))
            return null;

        string secret = RefreshTokenSecret.Generate();
        Guid familyId = Guid.NewGuid();
        DateTimeOffset expires = clock.GetUtcNow().Add(options.Value.RefreshLifetime);
        string access = Issue(subject, familyId, tenantIdentifier);

        RefreshSession<TUserKey> session = new(Guid.NewGuid(), familyId, verifiedUserId, RefreshTokenSecret.Hash(secret), expires)
        {
            SecurityStamp = verifiedSecurityStamp
        };
        await store.CreateAsync(session, cancellationToken);

        return new(access, secret, expires, familyId);
    }

    public async Task<IssuedIdentitySession?> RotateAsync(string refreshToken, string? tenantIdentifier = null,
        CancellationToken cancellationToken = default)
    {
        if (!SecurityIdentity.IsHash(refreshToken))
            return null;

        string replacement = RefreshTokenSecret.Generate();
        RefreshRotationResult<TUserKey> result = await store.RotateAsync(RefreshTokenSecret.Hash(refreshToken),
            RefreshTokenSecret.Hash(replacement), clock.GetUtcNow(), cancellationToken);
        if (result.Status != RefreshRotationStatus.Rotated || result.UserId is null || result.FamilyId is not Guid familyId
            || result.ExpiresAt is not DateTimeOffset expires)
            return null;

        string subject = Subject(result.UserId);
        if (!await CanSelectTenantAsync(subject, tenantIdentifier, cancellationToken))
        {
            await store.RevokeFamilyAsync(familyId, clock.GetUtcNow(), cancellationToken);
            return null;
        }

        return new(Issue(subject, familyId, tenantIdentifier), replacement, expires, familyId);
    }

    public async Task RevokeAsync(ClaimsPrincipal verifiedPrincipal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifiedPrincipal);
        if (SecurityIdentity.TryGetFamily(verifiedPrincipal, out Guid familyId)
            && await validator.ValidateAsync(verifiedPrincipal, cancellationToken))
            await store.RevokeFamilyAsync(familyId, clock.GetUtcNow(), cancellationToken);
    }

    private async Task<bool> CanSelectTenantAsync(string subject, string? identifier, CancellationToken cancellationToken)
    {
        if (identifier is null)
            return true;

        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > TenantInfo<TTenantKey>.MaximumIdentifierLength)
            return false;

        TenantInfo<TTenantKey>? tenant = await tenants.FindAsync(identifier, cancellationToken);
        if (tenant is null || !tenant.IsActive)
            return false;

        ClaimsPrincipal verified = new(new ClaimsIdentity([new Claim("sub", subject)], "CraftVerifiedSession"));

        return await membership.CanAccessAsync(verified, tenant, cancellationToken);
    }

    private string Issue(string subject, Guid familyId, string? tenantIdentifier)
    {
        List<Claim> claims = [new("sid", familyId.ToString("N"))];
        if (tenantIdentifier is not null)
            claims.Add(new(options.Value.TenantClaimType, tenantIdentifier));

        return jwt.IssueAccessToken(subject, claims);
    }

    private static string Subject(TUserKey id)
        => Convert.ToString(id, CultureInfo.InvariantCulture) ?? throw new InvalidOperationException("Account ID is missing.");

    #endregion
}
