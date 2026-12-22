namespace Craft.Identity.Sessions;

/// <summary>
/// Persistence contract. Store only the token hash; the secret is returned to the caller once.
/// </summary>
public sealed record RefreshSession<TKey>(Guid Id, Guid FamilyId, TKey UserId, string TokenHash,
    DateTimeOffset ExpiresAt, DateTimeOffset? ConsumedAt = null, DateTimeOffset? RevokedAt = null) where TKey : notnull
{
    /// <summary>Snapshot from the fully verified account sign-in; required by the durable Identity EF store.</summary>
    public string? SecurityStamp { get; init; }
}

public enum RefreshRotationStatus { Rotated, Invalid, Expired, Reused, Revoked }

public sealed record RefreshRotationResult<TKey>(RefreshRotationStatus Status, TKey? UserId) where TKey : notnull
{
    public Guid? FamilyId { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}

public interface IRefreshSessionStore<TKey> where TKey : notnull
{
    #region Public Methods

    Task CreateAsync(RefreshSession<TKey> session, CancellationToken cancellationToken = default);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically consume the presented hash and create its replacement for the same user/family.
    /// Reject expired/revoked sessions; reuse revokes the entire family. Return a user only when
    /// rotated, together with the family ID and unchanged expiry. Persist expiry checks using now; replacement expiry must not extend the family's
    /// absolute lifetime.
    /// </summary>
    Task<RefreshRotationResult<TKey>> RotateAsync(string presentedHash, string replacementHash, DateTimeOffset now, CancellationToken cancellationToken = default);

    #endregion Public Methods
}
