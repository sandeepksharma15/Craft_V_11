using Craft.Data;
using Craft.Identity.Models;
using Craft.IdentityEF.Security;
using Microsoft.EntityFrameworkCore;

namespace Craft.Permissions;

internal sealed class PermissionStorageFeature<TUser, TUserKey, TTenantKey> : PersistenceFeature
    where TUser : CraftUser<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    internal const string Epoch = "AuthorizationEpoch";

    public override void ConfigureModel(DbContext context, ModelBuilder model)
    {
        if (model.Model.FindEntityType(typeof(TenantMembership<TUserKey, TTenantKey>)) is null
            || model.Model.FindEntityType(typeof(TUser)) is null)
            throw new InvalidOperationException("Configure permission storage on the global Craft security context.");

        model.Entity<TenantMembership<TUserKey, TTenantKey>>().Property<Guid>(Epoch).HasDefaultValue(Guid.Empty);

        var state = model.Entity<AuthorizationState>();
        state.ToTable("CraftAuthorizationState");
        state.HasKey(row => row.Id);
        state.Property(row => row.Id).ValueGeneratedNever();
        state.Property(row => row.CatalogVersion).HasMaxLength(64);
        state.Property(row => row.Revision).IsConcurrencyToken();

        var revisions = model.Entity<ScopeRevision>();
        revisions.ToTable("CraftAuthorizationRevisions");
        revisions.HasKey(row => row.Partition);
        revisions.Property(row => row.Partition).HasMaxLength(66);
        revisions.Property(row => row.Revision).IsConcurrencyToken();

        var permissions = model.Entity<PermissionRecord>();
        permissions.ToTable("CraftPermissionDefinitions");
        permissions.HasKey(row => row.Code);
        permissions.Property(row => row.Code).HasMaxLength(128);
        permissions.Property(row => row.Name).HasMaxLength(200);
        permissions.Property(row => row.Group).HasMaxLength(200);

        var roles = model.Entity<RoleRecord>();
        roles.ToTable("CraftRoles");
        roles.HasKey(row => row.Id);
        roles.Property(row => row.Id).ValueGeneratedNever();
        roles.Property(row => row.Code).HasMaxLength(128);
        roles.Property(row => row.Name).HasMaxLength(200);
        roles.Property(row => row.Owner).HasMaxLength(66);
        roles.HasIndex(row => new { row.Scope, row.Owner, row.Code }).IsUnique();

        var grants = model.Entity<RoleGrant>();
        grants.ToTable("CraftRolePermissions");
        grants.HasKey(row => new { row.RoleId, row.Code });
        grants.Property(row => row.Code).HasMaxLength(128);
        grants.HasOne<RoleRecord>().WithMany().HasForeignKey(row => row.RoleId).OnDelete(DeleteBehavior.Restrict);
        grants.HasOne<PermissionRecord>().WithMany().HasForeignKey(row => row.Code).OnDelete(DeleteBehavior.Restrict);

        var tenant = model.Entity<TenantRoleAssignment<TUserKey, TTenantKey>>();
        tenant.ToTable("CraftTenantRoleAssignments");
        tenant.HasKey(row => new { row.UserId, row.TenantId, row.RoleId });
        tenant.HasOne<TenantMembership<TUserKey, TTenantKey>>().WithMany().HasForeignKey(row => new { row.UserId, row.TenantId })
            .OnDelete(DeleteBehavior.Cascade);
        tenant.HasOne<RoleRecord>().WithMany().HasForeignKey(row => row.RoleId).OnDelete(DeleteBehavior.Restrict);

        var global = model.Entity<GlobalRoleAssignment<TUserKey>>();
        global.ToTable("CraftGlobalRoleAssignments");
        global.HasKey(row => new { row.UserId, row.Scope, row.RoleId });
        global.HasOne<TUser>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        global.HasOne<RoleRecord>().WithMany().HasForeignKey(row => row.RoleId).OnDelete(DeleteBehavior.Restrict);

        var audit = model.Entity<AuthorizationAudit>();
        audit.ToTable("CraftAuthorizationAudit");
        audit.HasKey(row => row.Id);
        audit.Property(row => row.Id).ValueGeneratedNever();
        audit.Property(row => row.Actor).HasMaxLength(256);
        audit.Property(row => row.Partition).HasMaxLength(66);
        audit.Property(row => row.Operation).HasMaxLength(40);
        audit.Property(row => row.Target).HasMaxLength(256);
        audit.HasIndex(row => new { row.Partition, row.OccurredAtUtcTicks });
    }

    public override void PrepareChanges(DbContext context)
    {
        // Any tracked membership lifecycle change invalidates prior assignment epochs.
        foreach (var entry in context.ChangeTracker.Entries<TenantMembership<TUserKey, TTenantKey>>())
        {
            if (entry.State == EntityState.Added || entry.State == EntityState.Modified
                && (entry.Property(row => row.IsActive).IsModified || entry.Property(row => row.ExpiresAtUtcTicks).IsModified))
                entry.Property<Guid>(Epoch).CurrentValue = Guid.NewGuid();
        }
    }
}

public static class PermissionStorageOptions
{
    public static DbContextOptionsBuilder UseCraftPermissionStorage<TUser, TUserKey, TTenantKey>(this DbContextOptionsBuilder options)
        where TUser : CraftUser<TUserKey>
        where TUserKey : notnull, IEquatable<TUserKey>
        where TTenantKey : notnull
        => options.AddCraftDataFeature(new PermissionStorageFeature<TUser, TUserKey, TTenantKey>());

    public static DbContextOptionsBuilder UseCraftPermissionStorage<TUserKey, TTenantKey>(this DbContextOptionsBuilder options)
        where TUserKey : notnull, IEquatable<TUserKey>
        where TTenantKey : notnull
        => options.UseCraftPermissionStorage<CraftUser<TUserKey>, TUserKey, TTenantKey>();

    public static DbContextOptionsBuilder UseCraftPermissionStorage(this DbContextOptionsBuilder options)
        => options.UseCraftPermissionStorage<CraftUser, KeyType, KeyType>();
}
