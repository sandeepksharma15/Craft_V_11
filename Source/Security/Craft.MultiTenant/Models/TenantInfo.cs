namespace Craft.MultiTenant;

public sealed record TenantInfo<TKey> where TKey : notnull
{
    public const int MaximumIdentifierLength = 256;

    public TenantInfo(TKey id, string identifier, bool isActive = true)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (EqualityComparer<TKey>.Default.Equals(id, default) || id is string text && string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("A non-default tenant key is required.", nameof(id));

        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(identifier.Length, MaximumIdentifierLength, nameof(identifier));

        Id = id;
        Identifier = identifier;
        IsActive = isActive;
    }

    public TKey Id { get; }
    public string Identifier { get; }
    public bool IsActive { get; }
}
