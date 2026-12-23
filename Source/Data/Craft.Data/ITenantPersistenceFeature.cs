namespace Craft.Data;

/// <summary>Marks a persistence feature responsible for tenant ownership enforcement.</summary>
public interface ITenantPersistenceFeature;

/// <summary>Exposes the established, context-snapshotted tenant to optional persistence integrations.</summary>
public interface ITenantPersistenceFeature<TKey> : ITenantPersistenceFeature where TKey : notnull
{
    TKey TenantId { get; }
}
