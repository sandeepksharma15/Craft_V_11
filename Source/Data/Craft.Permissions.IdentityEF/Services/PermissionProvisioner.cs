using System.Data;
using Craft.Core.Results;
using Craft.Data;
using Craft.Identity.Models;
using Microsoft.EntityFrameworkCore;

namespace Craft.Permissions;

internal sealed class PermissionProvisioner<TContext, TUser, TUserKey, TTenantKey>(
    PermissionStore<TContext, TUser, TUserKey, TTenantKey> store) : IPermissionProvisioner<TUserKey, TTenantKey>
    where TContext : DbContext, ICraftDbContext
    where TUser : CraftUser<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    private const string Deployment = "deployment";

    public async Task<PermissionCatalogPlan> PlanAsync(CancellationToken cancellationToken = default)
    {
        await using TContext db = await store.OpenAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        PermissionCatalogPlan plan = await BuildPlanAsync(db, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return plan;
    }

    public async Task<Result> ApplyAsync(PermissionCatalogPlan reviewedPlan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reviewedPlan);
        await using TContext db = await store.OpenAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        PermissionCatalogPlan actual = await BuildPlanAsync(db, cancellationToken);
        if (reviewedPlan.TargetVersion != actual.TargetVersion || reviewedPlan.CurrentVersion != actual.CurrentVersion
            || reviewedPlan.Revision != actual.Revision)
            return Result.Failure(PermissionErrors.Conflict);

        AuthorizationState? state = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.StateAsync(db, cancellationToken);
        if (state is not null && state.CatalogVersion == store.Catalog.Version
            && actual.PermissionChanges.Count == 0 && actual.RoleChanges.Count == 0)
            return Result.Success();

        List<PermissionRecord> permissions = await db.Set<PermissionRecord>().ToListAsync(cancellationToken);
        List<RoleRecord> roles = await db.Set<RoleRecord>().Where(role => !role.IsCustom)
            .ToListAsync(cancellationToken);
        if (permissions.Any(row => !row.IsActive && store.Catalog.ByCode.ContainsKey(row.Code))
            || roles.Any(row => !row.IsActive && store.Catalog.Roles.Any(role => role.Code == row.Code && role.Scope == row.Scope)))
            return Result.Failure(new Error("permission.retired_code", "A retired permission or application role code cannot be reused.", ErrorKind.Conflict));

        if (state is null)
            db.Add(new AuthorizationState { Id = 1, CatalogVersion = store.Catalog.Version, Revision = 1 });
        else
        {
            if (!await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.LockAsync(db, state, cancellationToken))
                return Result.Failure(PermissionErrors.Conflict);
            await db.Set<AuthorizationState>().Where(row => row.Id == 1)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.CatalogVersion, store.Catalog.Version), cancellationToken);
        }

        // Retiring or narrowing a permission invalidates incompatible custom grants, even after a later scope expansion.
        foreach (PermissionRecord row in permissions.Where(row => row.IsActive))
        {
            PermissionScope remaining = store.Catalog.ByCode.TryGetValue(row.Code, out PermissionDefinition? next) ? next.Scopes : PermissionScope.None;
            if (remaining != row.Scopes)
            {
                await db.Set<RoleGrant>().Where(grant => grant.Code == row.Code && db.Set<RoleRecord>()
                    .Any(role => role.Id == grant.RoleId && role.IsCustom && (role.Scope & remaining) != role.Scope))
                    .ExecuteDeleteAsync(cancellationToken);
            }

            if (next is null)
                row.IsActive = false;
        }

        foreach (PermissionDefinition definition in store.Catalog.Definitions)
        {
            PermissionRecord? row = permissions.SingleOrDefault(row => row.Code == definition.Code);
            if (row is null)
            {
                row = new() { Code = definition.Code, IsActive = true };
                db.Add(row);
            }

            row.Name = definition.Name;
            row.Group = definition.Group;
            row.Scopes = definition.Scopes;
            row.Delegable = definition.Delegable;
        }

        foreach (RoleRecord retired in roles.Where(row => !store.Catalog.Roles.Any(role => role.Code == row.Code && role.Scope == row.Scope)))
            retired.IsActive = false;

        foreach (ApplicationRoleDefinition definition in store.Catalog.Roles)
        {
            RoleRecord? role = roles.SingleOrDefault(row => row.Code == definition.Code && row.Scope == definition.Scope);
            List<RoleGrant> grants = [];
            if (role is null)
            {
                role = new()
                {
                    Id = Guid.NewGuid(), Code = definition.Code, Scope = definition.Scope,
                    Owner = PermissionStore<TContext, TUser, TUserKey, TTenantKey>.Shared, IsActive = true
                };
                db.Add(role);
            }
            else
                grants = await db.Set<RoleGrant>().Where(grant => grant.RoleId == role.Id).ToListAsync(cancellationToken);

            role.Name = definition.Name;
            role.Delegable = definition.Delegable;
            db.RemoveRange(grants.Where(grant => !definition.Permissions.Contains(grant.Code, StringComparer.Ordinal)));
            Guid roleId = role.Id;
            db.AddRange(definition.Permissions.Except(grants.Select(grant => grant.Code), StringComparer.Ordinal)
                .Select(code => new RoleGrant { RoleId = roleId, Code = code }));
        }

        store.Audit(db, Deployment, "catalog", "catalog.apply", store.Catalog.Version, actual);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public Task<Result> AssignTenantRoleAsync(TUserKey userId, TTenantKey tenantId, string roleCode, CancellationToken cancellationToken = default)
        => PermissionKeys.IsValid(tenantId)
            ? AssignAsync(userId, PermissionScopeContext<TTenantKey>.Tenant(tenantId), roleCode, true, cancellationToken)
            : Task.FromResult(Result.Failure(PermissionErrors.Invalid));

    public Task<Result> AssignGlobalRoleAsync(TUserKey userId, PermissionScope scope, string roleCode, CancellationToken cancellationToken = default)
        => scope is PermissionScope.Application or PermissionScope.Platform
            ? AssignAsync(userId, PermissionScopeContext<TTenantKey>.Global(scope), roleCode, true, cancellationToken)
            : Task.FromResult(Result.Failure(PermissionErrors.Invalid));

    public Task<Result> RevokeTenantRoleAsync(TUserKey userId, TTenantKey tenantId, string roleCode, CancellationToken cancellationToken = default)
        => PermissionKeys.IsValid(tenantId)
            ? AssignAsync(userId, PermissionScopeContext<TTenantKey>.Tenant(tenantId), roleCode, false, cancellationToken)
            : Task.FromResult(Result.Failure(PermissionErrors.Invalid));

    public Task<Result> RevokeGlobalRoleAsync(TUserKey userId, PermissionScope scope, string roleCode, CancellationToken cancellationToken = default)
        => scope is PermissionScope.Application or PermissionScope.Platform
            ? AssignAsync(userId, PermissionScopeContext<TTenantKey>.Global(scope), roleCode, false, cancellationToken)
            : Task.FromResult(Result.Failure(PermissionErrors.Invalid));

    private async Task<Result> AssignAsync(TUserKey userId, PermissionScopeContext<TTenantKey> scope, string code, bool grant, CancellationToken token)
    {
        if (!PermissionKeys.IsValid(userId) || !PermissionCatalog.IsCode(code))
            return Result.Failure(PermissionErrors.Invalid);

        Result<bool> result = await store.WriteAsync(async db =>
        {
            RoleRecord? row = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.AvailableRoles(db, scope)
                .SingleOrDefaultAsync(role => role.Code == code, token);
            RoleDefinition? role = row is null ? null : (await store.DescribeAsync(db, [row], token)).SingleOrDefault();
            if (role is null)
                return Result<bool>.Failure(PermissionErrors.Forbidden);

            Result<bool> changed = await store.SetAssignmentAsync(db, userId, role, scope, grant, token);
            if (changed.IsSuccess && changed.Value)
                await store.TouchAsync(db, scope, Deployment, grant ? "assignment.provision" : "assignment.deprovision", PermissionKeys.Hash(userId),
                    new { role.Id, role.Code }, token);
            return changed;
        }, token);

        return result.IsSuccess ? Result.Success() : Result.Failure(result.Errors);
    }

    private async Task<PermissionCatalogPlan> BuildPlanAsync(TContext db, CancellationToken token)
    {
        AuthorizationState? state = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.StateAsync(db, token);
        List<PermissionRecord> permissions = await db.Set<PermissionRecord>().AsNoTracking().Where(row => row.IsActive).ToListAsync(token);
        List<CatalogPermissionChange> changes = [];
        foreach (PermissionRecord row in permissions)
        {
            PermissionDefinition previous = new(row.Code, row.Name, row.Group, row.Scopes, row.Delegable);
            if (!store.Catalog.ByCode.TryGetValue(row.Code, out PermissionDefinition? next) || previous != next)
                changes.Add(new(row.Code, previous, next));
        }

        changes.AddRange(store.Catalog.Definitions.Where(definition => !permissions.Any(row => row.Code == definition.Code))
            .Select(definition => new CatalogPermissionChange(definition.Code, null, definition)));

        List<RoleRecord> roles = await db.Set<RoleRecord>().AsNoTracking().Where(row => !row.IsCustom && row.IsActive).ToListAsync(token);
        var grants = await (from grant in db.Set<RoleGrant>().AsNoTracking()
                            join role in db.Set<RoleRecord>().AsNoTracking() on grant.RoleId equals role.Id
                            where !role.IsCustom && role.IsActive
                            select new { grant.RoleId, grant.Code }).ToListAsync(token);
        var byRole = grants.ToLookup(grant => grant.RoleId, grant => grant.Code);
        List<CatalogRoleChange> roleChanges = [];
        foreach (RoleRecord row in roles)
        {
            ApplicationRoleDefinition? next = store.Catalog.Roles.SingleOrDefault(role => role.Code == row.Code && role.Scope == row.Scope);
            string[] before = byRole[row.Id].Order(StringComparer.Ordinal).ToArray();
            string[] after = next?.Permissions.ToArray() ?? [];
            string[] added = after.Except(before, StringComparer.Ordinal).ToArray();
            string[] removed = before.Except(after, StringComparer.Ordinal).ToArray();
            if (next is null || added.Length != 0 || removed.Length != 0 || row.Delegable != next.Delegable || row.Name != next.Name)
                roleChanges.Add(new(row.Scope, row.Code, added, removed, next is null ? "retire" : "update", row.Delegable, next?.Delegable));
        }

        roleChanges.AddRange(store.Catalog.Roles.Where(role => !roles.Any(row => row.Code == role.Code && row.Scope == role.Scope))
            .Select(role => new CatalogRoleChange(role.Scope, role.Code, role.Permissions, [], "add", null, role.Delegable)));

        return new(state?.CatalogVersion ?? "", store.Catalog.Version, state?.Revision ?? 0,
            changes.OrderBy(change => change.Code, StringComparer.Ordinal).ToArray(),
            roleChanges.OrderBy(change => change.Scope).ThenBy(change => change.Code, StringComparer.Ordinal).ToArray());
    }
}
