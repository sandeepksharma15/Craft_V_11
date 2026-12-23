namespace Craft.IdentityEF.Security;

public sealed record SecuritySignInRequest(string UserName, string Password, string? AuthenticatorCode = null, string? TenantIdentifier = null)
{
    public override string ToString() => nameof(SecuritySignInRequest);
}

public sealed record SecurityRefreshRequest(string RefreshToken, string? TenantIdentifier = null)
{
    public override string ToString() => nameof(SecurityRefreshRequest);
}

public enum SecurityEventKind
{
    SignInSucceeded = 1,
    SignInDenied,
    RefreshSucceeded,
    RefreshDenied,
    SignedOut
}

/// <summary>Security operation outcome; never contains credentials, tokens or unverified identifiers.</summary>
public sealed class SecurityAuditEvent
{
    public Guid Id { get; init; }
    public long OccurredAtUtcTicks { get; init; }
    public SecurityEventKind Kind { get; init; }
    public Guid? FamilyId { get; init; }
}

public sealed record SecurityCleanupResult(int ExpiredFamilies, int ExpiredRevocations);
