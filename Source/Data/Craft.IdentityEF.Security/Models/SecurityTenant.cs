namespace Craft.IdentityEF.Security;

/// <summary>Global directory entry; never scoped to the current application tenant.</summary>
public sealed class SecurityTenant<TKey> where TKey : notnull
{
    public TKey Id { get; set; } = default!;
    public string Identifier { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class TenantMembership<TUserKey, TTenantKey>
    where TUserKey : notnull
    where TTenantKey : notnull
{
    public TUserKey UserId { get; set; } = default!;
    public TTenantKey TenantId { get; set; } = default!;
    public bool IsActive { get; set; } = true;

    // UTC ticks maintain ordering/comparison across relational providers, including SQLite.
    public long? ExpiresAtUtcTicks { get; set; }
}
