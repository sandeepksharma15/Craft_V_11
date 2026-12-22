namespace Craft.IdentityEF.Security;

public sealed class IdentitySessionOptions
{
    public TimeSpan RefreshLifetime { get; set; } = TimeSpan.FromDays(7);
    public string TenantClaimType { get; set; } = "tenant_id";

    internal static bool IsValid(IdentitySessionOptions options)
        => options.RefreshLifetime > TimeSpan.Zero && options.RefreshLifetime <= TimeSpan.FromDays(90)
            && !string.IsNullOrWhiteSpace(options.TenantClaimType)
            && options.TenantClaimType.Length <= 256
            && options.TenantClaimType is not ("sid" or "sub" or "jti" or "iss" or "aud" or "exp" or "nbf" or "iat" or "name" or "role")
            && options.TenantClaimType != System.Security.Claims.ClaimTypes.NameIdentifier;
}

public sealed record IssuedIdentitySession(string AccessToken, string RefreshToken, DateTimeOffset RefreshExpiresAt, Guid FamilyId)
{
    public override string ToString()
        => $"IssuedIdentitySession {{ FamilyId = {FamilyId}, RefreshExpiresAt = {RefreshExpiresAt:O} }}";
}
