using System.Buffers.Text;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Craft.Core.Results;
using Craft.Data;
using Craft.Identity.Models;
using Craft.IdentityEF.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Craft.Permissions;

internal sealed class PermissionStore<TContext, TUser, TUserKey, TTenantKey>(
    IDbContextFactory<TContext> factory, PermissionCatalog catalog, TimeProvider clock)
    where TContext : DbContext, ICraftDbContext
    where TUser : CraftUser<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    internal const string Shared = "shared";

    internal const int MaximumAssignments = 128;

    internal PermissionCatalog Catalog => catalog;

    internal async Task<TContext> OpenAsync(CancellationToken token)
    {
        TContext context = await factory.CreateDbContextAsync(token);
        if (!context.Database.IsRelational() || context.Persistence.FindFeature<PermissionStorageFeature<TUser, TUserKey, TTenantKey>>() is null
            || context.Persistence.FindFeature<ITenantPersistenceFeature>() is not null)
        {
            await context.DisposeAsync();
            throw new InvalidOperationException("Configure permission storage in the global security context, including at design time.");
        }

        return context;
    }

    internal static Task<AuthorizationState?> StateAsync(TContext db, CancellationToken token)
        => db.Set<AuthorizationState>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == 1, token);

    internal bool IsCurrent(AuthorizationState? state) => state?.CatalogVersion == catalog.Version;

    internal async Task<Guid?> ActiveEpochAsync(TContext db, TUserKey userId, PermissionScopeContext<TTenantKey> scope, CancellationToken token)
    {
        if (!PermissionKeys.IsValid(userId))
            return null;

        TUser? user = await db.Set<TUser>().AsNoTracking().SingleOrDefaultAsync(row => row.Id.Equals(userId), token);
        DateTimeOffset now = clock.GetUtcNow();
        if (user is not { IsActive: true, IsDeleted: false } || !EqualityComparer<TUserKey>.Default.Equals(user.Id, userId)
            || string.IsNullOrWhiteSpace(user.SecurityStamp) || user.LockoutEnabled && user.LockoutEnd > now)
            return null;

        if (scope.Scope != PermissionScope.Tenant)
            return Guid.Empty;

        var membership = await (from member in db.Set<TenantMembership<TUserKey, TTenantKey>>().AsNoTracking()
                                join tenant in db.Set<SecurityTenant<TTenantKey>>().AsNoTracking() on member.TenantId equals tenant.Id
                                where member.UserId.Equals(userId) && member.TenantId.Equals(scope.TenantId)
                                    && member.IsActive && tenant.IsActive
                                    && (member.ExpiresAtUtcTicks == null || member.ExpiresAtUtcTicks > now.UtcTicks)
                                select new { member.UserId, member.TenantId, Epoch = EF.Property<Guid>(member,
                                    PermissionStorageFeature<TUser, TUserKey, TTenantKey>.Epoch) }).SingleOrDefaultAsync(token);

        return membership is not null && EqualityComparer<TUserKey>.Default.Equals(membership.UserId, userId)
            && EqualityComparer<TTenantKey>.Default.Equals(membership.TenantId, scope.TenantId) ? membership.Epoch : null;
    }

    internal static IQueryable<RoleRecord> AvailableRoles(TContext db, PermissionScopeContext<TTenantKey> scope)
        => db.Set<RoleRecord>().AsNoTracking().Where(role => role.IsActive && role.Scope == scope.Scope
            && (!role.IsCustom && role.Owner == Shared
                || scope.Scope == PermissionScope.Tenant && role.IsCustom && role.Owner == scope.Partition));

    internal static IQueryable<Guid> AssignedRoleIds(TContext db, TUserKey userId, PermissionScopeContext<TTenantKey> scope, Guid epoch)
        => scope.Scope == PermissionScope.Tenant
            ? db.Set<TenantRoleAssignment<TUserKey, TTenantKey>>().AsNoTracking()
                .Where(row => row.UserId.Equals(userId) && row.TenantId.Equals(scope.TenantId) && row.MembershipEpoch == epoch)
                .Select(row => row.RoleId)
            : db.Set<GlobalRoleAssignment<TUserKey>>().AsNoTracking()
                .Where(row => row.UserId.Equals(userId) && row.Scope == scope.Scope).Select(row => row.RoleId);

    internal async Task<IReadOnlyList<RoleDefinition>> DescribeAsync(TContext db, IReadOnlyList<RoleRecord> roles, CancellationToken token)
    {
        if (roles.Count == 0)
            return [];

        Guid[] customIds = roles.Where(role => role.IsCustom).Select(role => role.Id).ToArray();
        var grants = await (from grant in db.Set<RoleGrant>().AsNoTracking()
                            join permission in db.Set<PermissionRecord>().AsNoTracking() on grant.Code equals permission.Code
                            where customIds.Contains(grant.RoleId) && permission.IsActive
                            select new { grant.RoleId, grant.Code }).ToListAsync(token);
        var byRole = grants.ToLookup(grant => grant.RoleId, grant => grant.Code);
        List<RoleDefinition> definitions = [];
        foreach (RoleRecord role in roles)
        {
            if (role.IsCustom)
            {
                string[] codes = byRole[role.Id]
                    .Where(code => catalog.ByCode.TryGetValue(code, out PermissionDefinition? permission) && permission.Scopes.HasFlag(role.Scope))
                    .Order(StringComparer.Ordinal).ToArray();
                definitions.Add(new(role.Id, role.Code, role.Name, role.Scope, true, true, Array.AsReadOnly(codes)));
            }
            else
            {
                ApplicationRoleDefinition? definition = catalog.Roles.SingleOrDefault(item => item.Scope == role.Scope && item.Code == role.Code);
                if (definition is not null)
                    definitions.Add(new(role.Id, definition.Code, definition.Name, definition.Scope, false, definition.Delegable, definition.Permissions));
            }
        }

        return definitions.AsReadOnly();
    }

    internal async Task<PermissionAccess?> AccessAsync(TContext db, TUserKey userId, PermissionScopeContext<TTenantKey> scope, CancellationToken token)
    {
        if (!IsCurrent(await StateAsync(db, token)))
            return null;

        Guid? epoch = await ActiveEpochAsync(db, userId, scope, token);
        if (epoch is null)
            return null;

        IQueryable<Guid> ids = AssignedRoleIds(db, userId, scope, epoch.Value);
        List<RoleRecord> roles = await AvailableRoles(db, scope).Where(role => ids.Contains(role.Id))
            .Take(MaximumAssignments + 1).ToListAsync(token);
        if (roles.Count > MaximumAssignments)
            return null;

        IReadOnlyList<RoleDefinition> definitions = await DescribeAsync(db, roles, token);
        long revision = await db.Set<ScopeRevision>().AsNoTracking().Where(row => row.Partition == scope.Partition)
            .Select(row => (long?)row.Revision).SingleOrDefaultAsync(token) ?? 0;
        string stamp = Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"{catalog.Version}:{scope.Partition}:{PermissionKeys.Hash(userId)}:{revision}:{epoch.Value:N}"))).AsSpan(0, 16));
        return new(scope.Scope, stamp,
            definitions.SelectMany(role => role.Permissions), definitions.Select(role => role.Code));
    }

    internal async Task<Result<T>> WriteAsync<T>(Func<TContext, Task<Result<T>>> operation, CancellationToken token)
    {
        await using TContext db = await OpenAsync(token);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        AuthorizationState? state = await StateAsync(db, token);
        if (!IsCurrent(state))
            return Result<T>.Failure(PermissionErrors.CatalogUnavailable);

        if (!await LockAsync(db, state!, token))
            return Result<T>.Failure(PermissionErrors.Conflict);

        Result<T> result = await operation(db);
        if (result.IsFailure)
            return result;

        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return result;
    }

    internal static async Task<bool> LockAsync(TContext db, AuthorizationState state, CancellationToken token)
        => await db.Set<AuthorizationState>().Where(row => row.Id == 1 && row.Revision == state.Revision
                && row.CatalogVersion == state.CatalogVersion && row.Revision < long.MaxValue)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Revision, row => row.Revision + 1), token) == 1;

    internal async Task TouchAsync(TContext db, PermissionScopeContext<TTenantKey> scope, string actor,
        string operation, string target, object details, CancellationToken token)
    {
        ScopeRevision? revision = await db.Set<ScopeRevision>().FindAsync([scope.Partition], token);
        if (revision is null)
            db.Add(new ScopeRevision { Partition = scope.Partition, Revision = 1 });
        else
            revision.Revision = checked(revision.Revision + 1);

        Audit(db, actor, scope.Partition, operation, target, details);
    }

    internal void Audit(TContext db, string actor, string partition, string operation, string target, object details)
        => db.Add(new AuthorizationAudit
        {
            Id = Guid.NewGuid(),
            OccurredAtUtcTicks = clock.GetUtcNow().UtcTicks,
            Actor = actor,
            Partition = partition,
            Operation = operation,
            Target = target,
            Details = JsonSerializer.Serialize(details)
        });

    internal async Task<Result<bool>> SetAssignmentAsync(TContext db, TUserKey userId, RoleDefinition role,
        PermissionScopeContext<TTenantKey> scope, bool grant, CancellationToken token)
    {
        Guid? epoch = await ActiveEpochAsync(db, userId, scope, token);
        // Revocation of an inactive member is useful as explicit cleanup.
        if (grant && epoch is null)
            return Result<bool>.Failure(PermissionErrors.Forbidden);

        if (scope.Scope == PermissionScope.Tenant)
        {
            TenantRoleAssignment<TUserKey, TTenantKey>? row = await db.Set<TenantRoleAssignment<TUserKey, TTenantKey>>()
                .FindAsync([userId, scope.TenantId, role.Id], token);
            if (row is not null && (!EqualityComparer<TUserKey>.Default.Equals(row.UserId, userId)
                || !EqualityComparer<TTenantKey>.Default.Equals(row.TenantId, scope.TenantId)))
                return Result<bool>.Failure(PermissionErrors.Forbidden);
            if (!grant)
            {
                if (row is null)
                    return Result<bool>.Success(false);
                db.Remove(row);
                return Result<bool>.Success(true);
            }

            if (row is not null && row.MembershipEpoch == epoch)
                return Result<bool>.Success(false);

            if (await AssignedRoleIds(db, userId, scope, epoch!.Value).CountAsync(token) >= MaximumAssignments)
                return Result<bool>.Failure(PermissionErrors.Invalid);

            if (row is null)
                db.Add(new TenantRoleAssignment<TUserKey, TTenantKey>
                {
                    UserId = userId,
                    TenantId = scope.TenantId,
                    RoleId = role.Id,
                    MembershipEpoch = epoch.Value
                });
            else
                row.MembershipEpoch = epoch.Value;
        }
        else
        {
            GlobalRoleAssignment<TUserKey>? row = await db.Set<GlobalRoleAssignment<TUserKey>>().FindAsync([userId, scope.Scope, role.Id], token);
            if (row is not null && !EqualityComparer<TUserKey>.Default.Equals(row.UserId, userId))
                return Result<bool>.Failure(PermissionErrors.Forbidden);
            if (!grant)
            {
                if (row is null)
                    return Result<bool>.Success(false);
                db.Remove(row);
                return Result<bool>.Success(true);
            }

            if (row is not null)
                return Result<bool>.Success(false);
            if (await AssignedRoleIds(db, userId, scope, Guid.Empty).CountAsync(token) >= MaximumAssignments)
                return Result<bool>.Failure(PermissionErrors.Invalid);

            db.Add(new GlobalRoleAssignment<TUserKey> { UserId = userId, Scope = scope.Scope, RoleId = role.Id });
        }

        return Result<bool>.Success(true);
    }
}

internal static class PermissionErrors
{
    internal static Error Forbidden { get; } = new("permission.forbidden", "Authorization operation is not permitted.", ErrorKind.Forbidden);

    internal static Error Invalid { get; } = new("permission.invalid", "Invalid authorization request.", ErrorKind.Validation);

    internal static Error Conflict { get; } = new("permission.conflict", "Authorization changed; reload and retry.", ErrorKind.Conflict);

    internal static Error CatalogUnavailable { get; } = new("permission.catalog_unavailable", "Authorization catalog is not synchronized.", ErrorKind.Unavailable);
}
