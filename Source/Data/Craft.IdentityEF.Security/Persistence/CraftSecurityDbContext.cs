using Craft.Identity.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Craft.IdentityEF.Security;

/// <summary>Opt-in global account, tenant membership and session database. Never tenant-route this context.</summary>
public abstract class CraftSecurityDbContext<TUser, TRole, TUserKey, TTenantKey>(DbContextOptions options)
    : CraftIdentityDbContext<TUser, TRole, TUserKey>(options)
    where TUser : CraftUser<TUserKey>
    where TRole : CraftRole<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    public DbSet<SecurityTenant<TTenantKey>> Tenants => Set<SecurityTenant<TTenantKey>>();
    public DbSet<TenantMembership<TUserKey, TTenantKey>> Memberships => Set<TenantMembership<TUserKey, TTenantKey>>();

    public DbSet<SecurityAuditEvent> SecurityEvents => Set<SecurityAuditEvent>();

    protected sealed override void ConfigureModel(ModelBuilder model)
    {
        EntityTypeBuilder<SecurityTenant<TTenantKey>> tenant = model.Entity<SecurityTenant<TTenantKey>>();
        tenant.ToTable("CraftTenants");
        tenant.HasKey(row => row.Id);
        tenant.Property(row => row.Id).ValueGeneratedNever();
        tenant.Property(row => row.Identifier).IsRequired().HasMaxLength(256);
        tenant.HasIndex(row => row.Identifier).IsUnique();

        EntityTypeBuilder<TenantMembership<TUserKey, TTenantKey>> member = model.Entity<TenantMembership<TUserKey, TTenantKey>>();
        member.ToTable("CraftTenantMemberships");
        member.HasKey(row => new { row.UserId, row.TenantId });
        member.HasOne<TUser>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        member.HasOne<SecurityTenant<TTenantKey>>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);

        EntityTypeBuilder<RefreshFamily<TUserKey>> family = model.Entity<RefreshFamily<TUserKey>>();
        family.ToTable("CraftRefreshFamilies");
        family.HasKey(row => row.Id);
        family.Property(row => row.Id).ValueGeneratedNever();
        family.Property(row => row.SecurityStamp).IsRequired().HasMaxLength(256);
        family.HasOne<TUser>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        family.HasIndex(row => row.ExpiresAtUtcTicks);

        EntityTypeBuilder<RefreshTokenEntry> token = model.Entity<RefreshTokenEntry>();
        token.ToTable("CraftRefreshTokens");
        token.HasKey(row => row.Id);
        token.Property(row => row.Id).ValueGeneratedNever();
        token.Property(row => row.TokenHash).IsRequired().HasMaxLength(64);
        token.HasIndex(row => row.TokenHash).IsUnique();
        token.HasOne<RefreshFamily<TUserKey>>().WithMany().HasForeignKey(row => row.FamilyId).OnDelete(DeleteBehavior.Cascade);

        EntityTypeBuilder<TokenRevocation> revocation = model.Entity<TokenRevocation>();
        revocation.ToTable("CraftTokenRevocations");
        revocation.HasKey(row => row.Key);
        revocation.Property(row => row.Key).HasMaxLength(64);
        revocation.HasIndex(row => row.RetainUntilUtcTicks);

        EntityTypeBuilder<SecurityAuditEvent> audit = model.Entity<SecurityAuditEvent>();
        audit.ToTable("CraftSecurityEvents");
        audit.HasKey(row => row.Id);
        audit.Property(row => row.Id).ValueGeneratedNever();
        audit.HasIndex(row => row.OccurredAtUtcTicks);

        ConfigureSecurityModel(model);
    }

    protected virtual void ConfigureSecurityModel(ModelBuilder model) { }
}

public abstract class CraftSecurityDbContext(DbContextOptions options)
    : CraftSecurityDbContext<CraftUser, CraftRole, KeyType, KeyType>(options);
