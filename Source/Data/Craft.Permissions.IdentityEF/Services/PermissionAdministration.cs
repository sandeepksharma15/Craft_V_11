using System.Data;
using Craft.Core.Abstractions;
using Craft.Core.Results;
using Craft.Data;
using Craft.Identity.Models;
using Microsoft.EntityFrameworkCore;

namespace Craft.Permissions;

internal sealed class PermissionAdministration<TContext, TUser, TUserKey, TTenantKey>(
    PermissionStore<TContext, TUser, TUserKey, TTenantKey> store, ICurrentUser<TUserKey> user,
    PermissionSettings settings, ICurrentTenant<TTenantKey>? tenant = null) : IPermissionAdministration<TUserKey>
    where TContext : DbContext, ICraftDbContext
    where TUser : CraftUser<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    #region Methods

    public async Task<Result<IReadOnlyList<RoleDefinition>>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var identity = CurrentIdentity();
        if (identity is null)
            return Result<IReadOnlyList<RoleDefinition>>.Failure(PermissionErrors.Forbidden);

        await using TContext db = await store.OpenAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        PermissionAccess? access = await store.AccessAsync(db, identity.Value.UserId, identity.Value.Scope, cancellationToken);
        if (access is null || !CanRead(access))
            return Result<IReadOnlyList<RoleDefinition>>.Failure(PermissionErrors.Forbidden);

        List<RoleRecord> rows = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.AvailableRoles(db, identity.Value.Scope)
            .OrderBy(role => role.Code).ToListAsync(cancellationToken);
        IReadOnlyList<RoleDefinition> roles = await store.DescribeAsync(db, rows, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<IReadOnlyList<RoleDefinition>>.Success(roles);
    }

    public async Task<Result<IReadOnlyList<Guid>>> ListUserRolesAsync(TUserKey userId, CancellationToken cancellationToken = default)
    {
        var identity = CurrentIdentity();
        if (identity is null || !PermissionKeys.IsValid(userId))
            return Result<IReadOnlyList<Guid>>.Failure(PermissionErrors.Forbidden);

        await using TContext db = await store.OpenAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        PermissionAccess? access = await store.AccessAsync(db, identity.Value.UserId, identity.Value.Scope, cancellationToken);
        Guid? epoch = await store.ActiveEpochAsync(db, userId, identity.Value.Scope, cancellationToken);
        if (access is null || !CanRead(access) || epoch is null)
            return Result<IReadOnlyList<Guid>>.Failure(PermissionErrors.Forbidden);

        IQueryable<Guid> ids = PermissionStore<TContext, TUser, TUserKey, TTenantKey>.AssignedRoleIds(db, userId, identity.Value.Scope, epoch.Value);
        Guid[] roles = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.AvailableRoles(db, identity.Value.Scope)
            .Where(role => ids.Contains(role.Id)).Select(role => role.Id).ToArrayAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<IReadOnlyList<Guid>>.Success(Array.AsReadOnly(roles));
    }

    public Task<Result<Guid>> CreateRoleAsync(RoleInput input, CancellationToken cancellationToken = default)
        => WithWriteAsync(PermissionCatalog.ManageRoles, (db, scope, actor, access) =>
            CreateAsync(db, scope, actor, access, input, cancellationToken), cancellationToken);

    public Task<Result<Guid>> CloneRoleAsync(RoleClone input, CancellationToken cancellationToken = default)
        => WithWriteAsync(PermissionCatalog.ManageRoles, async (db, scope, actor, access) =>
        {
            if (input is null)
                return Result<Guid>.Failure(PermissionErrors.Invalid);

            RoleDefinition? source = await FindRoleAsync(db, scope, input.SourceRoleId, cancellationToken);
            if (source is null || !CanDelegate(access, source))
                return Result<Guid>.Failure(PermissionErrors.Forbidden);

            return await CreateAsync(db, scope, actor, access, new(input.Code, input.Name, source.Permissions), cancellationToken);
        }, cancellationToken);

    public async Task<Result> UpdateRoleAsync(Guid roleId, RoleUpdate input, CancellationToken cancellationToken = default)
    {
        Result<bool> result = await WithWriteAsync(PermissionCatalog.ManageRoles, async (db, scope, actor, access) =>
        {
            if (input is null || !PermissionCatalog.IsName(input.Name) || !ValidCodes(input.Permissions, scope.Scope))
                return Result<bool>.Failure(PermissionErrors.Invalid);

            RoleDefinition? role = await FindRoleAsync(db, scope, roleId, cancellationToken);
            if (role is not { IsCustom: true } || !CanDelegate(access, role) || !CanGrant(access, input.Permissions))
                return Result<bool>.Failure(PermissionErrors.Forbidden);

            RoleRecord row = await db.Set<RoleRecord>().SingleAsync(r => r.Id == roleId && r.Owner == scope.Partition, cancellationToken);
            List<RoleGrant> old = await db.Set<RoleGrant>().Where(grant => grant.RoleId == roleId).ToListAsync(cancellationToken);
            string[] added = input.Permissions.Except(old.Select(grant => grant.Code), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string[] removed = old.Select(grant => grant.Code).Except(input.Permissions, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string previousName = row.Name;
            if (added.Length == 0 && removed.Length == 0 && previousName == input.Name)
                return Result<bool>.Success(false);

            db.RemoveRange(old.Where(grant => removed.Contains(grant.Code, StringComparer.Ordinal)));
            db.AddRange(added.Select(code => new RoleGrant { RoleId = roleId, Code = code }));
            row.Name = input.Name;
            await store.TouchAsync(db, scope, actor, "role.update", role.Code,
                new { PreviousName = previousName, input.Name, Added = added, Removed = removed }, cancellationToken);
            return Result<bool>.Success(true);
        }, cancellationToken);

        return ToResult(result);
    }

    public async Task<Result> DeactivateRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        Result<bool> result = await WithWriteAsync(PermissionCatalog.ManageRoles, async (db, scope, actor, access) =>
        {
            RoleDefinition? role = await FindRoleAsync(db, scope, roleId, cancellationToken);
            if (role is not { IsCustom: true } || !CanDelegate(access, role))
                return Result<bool>.Failure(PermissionErrors.Forbidden);

            RoleRecord row = await db.Set<RoleRecord>().SingleAsync(item => item.Id == roleId && item.Owner == scope.Partition, cancellationToken);
            row.IsActive = false;
            await store.TouchAsync(db, scope, actor, "role.deactivate", role.Code, new { role.Permissions }, cancellationToken);
            return Result<bool>.Success(true);
        }, cancellationToken);

        return ToResult(result);
    }

    public Task<Result> AssignRoleAsync(TUserKey userId, Guid roleId, CancellationToken cancellationToken = default)
        => ChangeAssignmentAsync(userId, roleId, true, cancellationToken);

    public Task<Result> RevokeRoleAsync(TUserKey userId, Guid roleId, CancellationToken cancellationToken = default)
        => ChangeAssignmentAsync(userId, roleId, false, cancellationToken);

    private async Task<Result> ChangeAssignmentAsync(TUserKey userId, Guid roleId, bool grant, CancellationToken token)
    {
        Result<bool> result = await WithWriteAsync(PermissionCatalog.AssignRoles, async (db, scope, actor, access) =>
        {
            if (!PermissionKeys.IsValid(userId))
                return Result<bool>.Failure(PermissionErrors.Invalid);

            // A delegated administrator cannot assign or revoke their own roles.
            if (actor == PermissionKeys.Hash(userId))
                return Result<bool>.Failure(PermissionErrors.Forbidden);

            RoleDefinition? role = await FindRoleAsync(db, scope, roleId, token);
            if (role is null || !CanDelegate(access, role))
                return Result<bool>.Failure(PermissionErrors.Forbidden);

            Result<bool> changed = await store.SetAssignmentAsync(db, userId, role, scope, grant, token);
            if (changed.IsSuccess && changed.Value)
                await store.TouchAsync(db, scope, actor, grant ? "assignment.grant" : "assignment.revoke",
                    PermissionKeys.Hash(userId), new { role.Id, role.Code }, token);

            return changed;
        }, token);

        return ToResult(result);
    }

    private async Task<Result<Guid>> CreateAsync(TContext db, PermissionScopeContext<TTenantKey> scope, string actor,
        PermissionAccess access, RoleInput input, CancellationToken token)
    {
        if (scope.Scope != PermissionScope.Tenant)
            return Result<Guid>.Failure(PermissionErrors.Forbidden);
        if (input is null || !PermissionCatalog.IsCode(input.Code) || input.Code.StartsWith("tenant.", StringComparison.Ordinal)
            || !PermissionCatalog.IsCode("tenant." + input.Code) || !PermissionCatalog.IsName(input.Name)
            || !ValidCodes(input.Permissions, scope.Scope))
            return Result<Guid>.Failure(PermissionErrors.Invalid);
        if (!CanGrant(access, input.Permissions))
            return Result<Guid>.Failure(PermissionErrors.Forbidden);

        string code = "tenant." + input.Code;
        IQueryable<RoleRecord> owned = db.Set<RoleRecord>().Where(role => role.Scope == scope.Scope && role.Owner == scope.Partition);
        if (await owned.AnyAsync(role => role.Code == code, token) || await owned.CountAsync(token) >= 512)
            return Result<Guid>.Failure(PermissionErrors.Conflict);

        RoleRecord role = new()
        {
            Id = Guid.NewGuid(), Code = code, Name = input.Name, Scope = scope.Scope, Owner = scope.Partition,
            IsCustom = true, Delegable = true, IsActive = true
        };
        db.Add(role);
        db.AddRange(input.Permissions.Select(permission => new RoleGrant { RoleId = role.Id, Code = permission }));
        await store.TouchAsync(db, scope, actor, "role.create", code, new { input.Name, input.Permissions }, token);
        return Result<Guid>.Success(role.Id);
    }

    private async Task<RoleDefinition?> FindRoleAsync(TContext db, PermissionScopeContext<TTenantKey> scope,
        Guid id, CancellationToken token)
    {
        RoleRecord? row = await PermissionStore<TContext, TUser, TUserKey, TTenantKey>.AvailableRoles(db, scope)
            .SingleOrDefaultAsync(role => role.Id == id, token);
        if (row is null)
            return null;

        return (await store.DescribeAsync(db, [row], token)).SingleOrDefault();
    }

    private bool ValidCodes(IReadOnlyList<string>? permissions, PermissionScope scope)
        => permissions is not null && permissions.Count <= PermissionCatalog.MaximumPermissions
            && permissions.All(code => code is not null && store.Catalog.ByCode.TryGetValue(code, out PermissionDefinition? definition)
                && definition.Scopes.HasFlag(scope))
            && permissions.Distinct(StringComparer.Ordinal).Count() == permissions.Count;

    private bool CanGrant(PermissionAccess actor, IEnumerable<string> codes)
        => codes.All(code => actor.Permissions.Contains(code)
            && store.Catalog.ByCode.TryGetValue(code, out PermissionDefinition? definition) && definition.Delegable);

    private bool CanDelegate(PermissionAccess actor, RoleDefinition role)
        => role.Delegable && CanGrant(actor, role.Permissions);

    private static bool CanRead(PermissionAccess access)
        => access.Permissions.Contains(PermissionCatalog.ManageRoles) || access.Permissions.Contains(PermissionCatalog.AssignRoles);

    private (TUserKey UserId, PermissionScopeContext<TTenantKey> Scope)? CurrentIdentity()
    {
        PermissionScopeContext<TTenantKey>? scope = PermissionScopeContext<TTenantKey>.Resolve(settings.DefaultScope, tenant);
        return scope is not null && user.IsAuthenticated && user.TryGetId(out TUserKey? id) && PermissionKeys.IsValid(id)
            ? (id, scope) : null;
    }

    private Task<Result<T>> WithWriteAsync<T>(string requirement,
        Func<TContext, PermissionScopeContext<TTenantKey>, string, PermissionAccess, Task<Result<T>>> operation, CancellationToken token)
    {
        var identity = CurrentIdentity();
        if (identity is null)
            return Task.FromResult(Result<T>.Failure(PermissionErrors.Forbidden));

        return store.WriteAsync(async db =>
        {
            PermissionAccess? access = await store.AccessAsync(db, identity.Value.UserId, identity.Value.Scope, token);
            if (access is null || !access.Permissions.Contains(requirement))
                return Result<T>.Failure(PermissionErrors.Forbidden);

            return await operation(db, identity.Value.Scope, PermissionKeys.Hash(identity.Value.UserId), access);
        }, token);
    }

    private static Result ToResult(Result<bool> result)
        => result.IsSuccess ? Result.Success() : Result.Failure(result.Errors);

    #endregion
}
