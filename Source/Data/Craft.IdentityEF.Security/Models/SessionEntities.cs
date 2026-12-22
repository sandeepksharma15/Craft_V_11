namespace Craft.IdentityEF.Security;

internal sealed class RefreshFamily<TKey> where TKey : notnull
{
    public Guid Id { get; set; }
    public TKey UserId { get; set; } = default!;
    public string SecurityStamp { get; set; } = string.Empty;
    public long ExpiresAtUtcTicks { get; set; }
    public long? RevokedAtUtcTicks { get; set; }
    public long Version { get; set; }
}

internal sealed class RefreshTokenEntry
{
    public Guid Id { get; set; }
    public Guid FamilyId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public long? ConsumedAtUtcTicks { get; set; }
}

internal sealed class TokenRevocation
{
    public string Key { get; set; } = string.Empty;
    public long RetainUntilUtcTicks { get; set; }
}
