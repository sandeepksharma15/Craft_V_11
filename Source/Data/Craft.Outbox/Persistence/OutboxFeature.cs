using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Craft.Outbox;

public sealed class OutboxFeature : PersistenceFeature
{
    #region Fields

    private readonly string? _partition;
    private readonly Type? _tenantKeyType;
    private readonly Func<ICraftDbContext, bool>? _matchesTenant;

    #endregion

    #region Constructors

    public OutboxFeature() : this("global", null, null) { }

    private OutboxFeature(string? partition, Type? tenantKeyType, Func<ICraftDbContext, bool>? matchesTenant)
    {
        _partition = partition;
        _tenantKeyType = tenantKeyType;
        _matchesTenant = matchesTenant;
    }

    #endregion

    #region Properties

    public string Partition => _partition ?? throw new InvalidOperationException("Establish the tenant before accessing its outbox.");

    #endregion

    #region Methods

    public static OutboxFeature ForTenant<TKey>(ICurrentTenant<TKey> tenant) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(tenant);
        Type keyType = typeof(TKey);
        string type = keyType == typeof(long) ? "long" : keyType == typeof(int) ? "int"
            : keyType == typeof(Guid) ? "guid" : keyType == typeof(string) ? "string"
            : throw new NotSupportedException("Outbox tenant keys must be int, long, Guid or string.");

        string? partition = null;
        Func<ICraftDbContext, bool>? matchesTenant = null;
        if (tenant.IsAvailable && tenant.TryGetId(out TKey? key) && !EqualityComparer<TKey>.Default.Equals(key, default)
            && key is not string { Length: > 256 } && (key is not string text || !string.IsNullOrWhiteSpace(text)))
        {
            if (key is string tenantKey)
                _ = new UTF8Encoding(false, true).GetByteCount(tenantKey);

            byte[] hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Type = type, Key = key }));
            partition = "t:" + Convert.ToHexString(hash);
            matchesTenant = craft => craft.Persistence.FindFeature<ITenantPersistenceFeature<TKey>>() is { } established
                && EqualityComparer<TKey>.Default.Equals(established.TenantId, key);
        }

        return new OutboxFeature(partition, keyType, matchesTenant);
    }

    public override void ConfigureModel(DbContext context, ModelBuilder modelBuilder)
    {
        ValidateTenantModel(modelBuilder.Model);

        var entity = modelBuilder.Entity<OutboxRecord>();
        entity.ToTable("CraftOutbox");
        entity.HasKey(record => record.EventId);
        entity.Property(record => record.EventId).ValueGeneratedNever();
        entity.Property(record => record.EventType).HasMaxLength(128).IsRequired();
        entity.Property(record => record.Partition).HasMaxLength(66).IsRequired();
        entity.Property(record => record.Payload).IsRequired();
        entity.HasIndex(record => new { record.Partition, record.PublishedOnUtc, record.DeadLetteredOnUtc, record.AvailableOnUtc });

        // Parameterize the partition from the current context, not the cached model's first tenant.
        ParameterExpression row = Expression.Parameter(typeof(OutboxRecord), "row");
        MemberExpression persistence = Expression.Property(Expression.Constant(context), nameof(ICraftDbContext.Persistence));
        MethodCallExpression feature = Expression.Call(persistence, nameof(CraftPersistence.FindFeature), [typeof(OutboxFeature)]);
        entity.HasQueryFilter(Expression.Lambda<Func<OutboxRecord, bool>>(
            Expression.Equal(Expression.Property(row, nameof(OutboxRecord.Partition)), Expression.Property(feature, nameof(Partition))), row));
    }

    public override void ValidateChanges(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<OutboxRecord>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            EnsureScope((ICraftDbContext)context);
            if (entry.State != EntityState.Added || entry.Entity.Partition != Partition)
                throw new InvalidOperationException("Outbox rows can only be appended through the unit of work.");
        }
    }

    internal static OutboxFeature Require(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not ICraftDbContext craft || !context.Database.IsRelational()
            || craft.Persistence.FindFeature<OutboxFeature>() is not OutboxFeature feature)
            throw new InvalidOperationException("Configure the outbox on a relational Craft DbContext.");
        feature.ValidateTenantModel(context.Model);
        feature.EnsureScope(craft);
        return feature;
    }

    private void EnsureScope(ICraftDbContext craft)
    {
        if (_tenantKeyType is null)
        {
            if (craft.Persistence.FindFeature<ITenantPersistenceFeature>() is not null)
                throw new InvalidOperationException("A multi-tenant context requires a tenant outbox.");
        }
        else if (_matchesTenant?.Invoke(craft) != true)
            throw new InvalidOperationException("Outbox scope must match the context's established tenant.");
    }

    private void ValidateTenantModel(IReadOnlyModel model)
    {
        bool incompatibleTenant = model.GetEntityTypes().SelectMany(entity => entity.ClrType.GetInterfaces())
            .Any(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IHasTenant<>)
                && type.GenericTypeArguments[0] != _tenantKeyType);
        if (incompatibleTenant)
            throw new InvalidOperationException("Configure a tenant outbox with the same key type as the tenant-owned entities.");
    }

    #endregion
}
