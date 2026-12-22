using System.Security.Claims;
using Craft.Identity.Models;
using Craft.MultiTenant;
using Microsoft.EntityFrameworkCore;

namespace Craft.IdentityEF.Security;

internal sealed class IdentityTenantStore<TContext, TUser, TRole, TUserKey, TTenantKey>(
    IDbContextFactory<TContext> factory, TimeProvider clock) : ITenantStore<TTenantKey>, ITenantAccessPolicy<TTenantKey>
    where TContext : CraftSecurityDbContext<TUser, TRole, TUserKey, TTenantKey>
    where TUser : CraftUser<TUserKey>
    where TRole : CraftRole<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>, IParsable<TUserKey>
    where TTenantKey : notnull
{
    public async ValueTask<TenantInfo<TTenantKey>?> FindAsync(string identifier, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        if (identifier.Length > TenantInfo<TTenantKey>.MaximumIdentifierLength)
            return null;

        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        SecurityTenant<TTenantKey>? tenant = await context.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Identifier == identifier, cancellationToken);

        return tenant is not null && string.Equals(tenant.Identifier, identifier, StringComparison.Ordinal)
            ? new(tenant.Id, tenant.Identifier, tenant.IsActive) : null;
    }

    public async ValueTask<bool> CanAccessAsync(ClaimsPrincipal user, TenantInfo<TTenantKey> tenant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(tenant);
        if (!tenant.IsActive || !SecurityIdentity.TryGetUserId(user, out TUserKey id))
            return false;

        return await CanAccessAsync(id, tenant, cancellationToken);
    }

    internal async Task<bool> CanAccessAsync(TUserKey id, TenantInfo<TTenantKey> tenant, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        await using TContext context = await factory.CreateDbContextAsync(cancellationToken);
        TUser? user = await context.Users.AsNoTracking().SingleOrDefaultAsync(row => row.Id.Equals(id), cancellationToken);
        if (!SecurityIdentity.IsActive(user, now) || !EqualityComparer<TUserKey>.Default.Equals(user!.Id, id))
            return false;

        var membership = await (from member in context.Memberships.AsNoTracking()
                                join entry in context.Tenants.AsNoTracking() on member.TenantId equals entry.Id
                                where member.UserId.Equals(id) && member.TenantId.Equals(tenant.Id)
                                    && member.IsActive && entry.IsActive
                                    && (member.ExpiresAtUtcTicks == null || member.ExpiresAtUtcTicks > now.UtcTicks)
                                select new { member.UserId, member.TenantId, entry.Identifier })
            .SingleOrDefaultAsync(cancellationToken);

        return membership is not null && EqualityComparer<TUserKey>.Default.Equals(membership.UserId, id)
            && EqualityComparer<TTenantKey>.Default.Equals(membership.TenantId, tenant.Id)
            && string.Equals(membership.Identifier, tenant.Identifier, StringComparison.Ordinal);
    }
}
