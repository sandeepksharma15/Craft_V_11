using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text.Json;
using Craft.Core.Abstractions;
using Craft.Data;
using Microsoft.EntityFrameworkCore;

namespace Craft.Notifications;

public sealed class NotificationFeature : PersistenceFeature
{
    #region Fields

    private readonly string? _partition;
    private readonly Type? _tenantKeyType;
    private readonly Func<ICraftDbContext, bool>? _matchesTenant;

    #endregion

    #region Constructors

    public NotificationFeature() : this("global", null, null) { }

    private NotificationFeature(string? partition, Type? tenantKeyType, Func<ICraftDbContext, bool>? matchesTenant)
    {
        _partition = partition;
        _tenantKeyType = tenantKeyType;
        _matchesTenant = matchesTenant;
    }

    #endregion

    #region Properties

    public string Partition => _partition ?? throw new InvalidOperationException("Establish the tenant before accessing its notifications.");

    #endregion

    #region Methods

    public static NotificationFeature ForTenant<TKey>(ICurrentTenant<TKey> tenant) where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (!NotificationValidation.IsSupportedKey<TKey>())
            throw new NotSupportedException("Notification tenant keys must be int, long, Guid or string.");
        if (!tenant.IsAvailable || !tenant.TryGetId(out TKey? key) || !NotificationValidation.IsValidKey(key))
            return new(null, typeof(TKey), null);

        return new("t:" + HashKey(key), typeof(TKey), craft =>
            craft.Persistence.FindFeature<ITenantPersistenceFeature<TKey>>() is { } established
            && EqualityComparer<TKey>.Default.Equals(established.TenantId, key));
    }

    public override void ConfigureModel(DbContext context, ModelBuilder modelBuilder)
    {
        var notifications = modelBuilder.Entity<NotificationRecord>();
        notifications.ToTable("CraftNotifications");
        notifications.HasKey(row => row.Id);
        notifications.Property(row => row.Id).ValueGeneratedNever();
        notifications.Property(row => row.Partition).HasMaxLength(66);
        notifications.Property(row => row.Recipient).HasMaxLength(64);
        notifications.Property(row => row.Category).HasMaxLength(64);
        notifications.Property(row => row.Title).HasMaxLength(200);
        notifications.Property(row => row.Message).HasMaxLength(4000);
        notifications.HasIndex(row => new { row.Partition, row.Recipient, row.DismissedOnUtc, row.ReadOnUtc, row.CreatedOnUtc });
        notifications.HasQueryFilter(PartitionFilter<NotificationRecord>(context));

        var preferences = modelBuilder.Entity<NotificationPreferenceRecord>();
        preferences.ToTable("CraftNotificationPreferences");
        preferences.HasKey(row => new { row.Partition, row.Recipient, row.Category });
        preferences.Property(row => row.Partition).HasMaxLength(66);
        preferences.Property(row => row.Recipient).HasMaxLength(64);
        preferences.Property(row => row.Category).HasMaxLength(64);
        preferences.HasQueryFilter(PartitionFilter<NotificationPreferenceRecord>(context));
    }

    public override void ValidateChanges(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<NotificationRecord>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            EnsureScope((ICraftDbContext)context);
            if (entry.State != EntityState.Added || entry.Entity.Partition != Partition)
                throw new InvalidOperationException("Notification rows can only be appended in their established scope.");
        }
        foreach (var entry in context.ChangeTracker.Entries<NotificationPreferenceRecord>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            EnsureScope((ICraftDbContext)context);
            if (entry.State == EntityState.Deleted || entry.Entity.Partition != Partition)
                throw new InvalidOperationException("Preferences can only be written in their established scope.");
        }
    }

    internal static NotificationFeature Require(DbContext context)
    {
        if (context is not ICraftDbContext craft || !context.Database.IsRelational()
            || craft.Persistence.FindFeature<NotificationFeature>() is not { } feature)
            throw new InvalidOperationException("Configure notification storage on a relational Craft DbContext.");
        feature.EnsureScope(craft);
        return feature;
    }

    internal static string HashKey<TKey>(TKey key) where TKey : notnull
    {
        if (!NotificationValidation.IsValidKey(key))
            throw new ArgumentException("Invalid notification key.", nameof(key));
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Type = typeof(TKey).FullName, Key = key })));
    }

    private void EnsureScope(ICraftDbContext craft)
    {
        if (_tenantKeyType is null)
        {
            if (craft.Persistence.FindFeature<ITenantPersistenceFeature>() is not null)
                throw new InvalidOperationException("A multi-tenant context requires tenant notification storage.");
        }
        else if (_matchesTenant?.Invoke(craft) != true)
            throw new InvalidOperationException("Notification scope must match the context's established tenant.");
    }

    private static Expression<Func<TEntity, bool>> PartitionFilter<TEntity>(DbContext context)
    {
        ParameterExpression row = Expression.Parameter(typeof(TEntity), "row");
        MemberExpression persistence = Expression.Property(Expression.Constant(context), nameof(ICraftDbContext.Persistence));
        MethodCallExpression feature = Expression.Call(persistence, nameof(CraftPersistence.FindFeature), [typeof(NotificationFeature)]);
        return Expression.Lambda<Func<TEntity, bool>>(
            Expression.Equal(Expression.Property(row, nameof(Partition)), Expression.Property(feature, nameof(Partition))), row);
    }

    #endregion
}
