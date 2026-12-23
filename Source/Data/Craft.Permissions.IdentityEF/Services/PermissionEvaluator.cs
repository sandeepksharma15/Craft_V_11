using System.Data;
using Craft.Core.Abstractions;
using Craft.Data;
using Craft.Identity.Models;
using Microsoft.EntityFrameworkCore;

namespace Craft.Permissions;

internal sealed record PermissionSettings(PermissionScope DefaultScope);

internal sealed class PermissionEvaluator<TContext, TUser, TUserKey, TTenantKey>(
    PermissionStore<TContext, TUser, TUserKey, TTenantKey> store, ICurrentUser<TUserKey> user,
    PermissionSettings settings, ICurrentTenant<TTenantKey>? tenant = null) : IPermissionEvaluator
    where TContext : DbContext, ICraftDbContext
    where TUser : CraftUser<TUserKey>
    where TUserKey : notnull, IEquatable<TUserKey>
    where TTenantKey : notnull
{
    public async Task<PermissionAccess?> GetAccessAsync(PermissionScope scope = PermissionScope.None, CancellationToken cancellationToken = default)
    {
        PermissionScopeContext<TTenantKey>? context = PermissionScopeContext<TTenantKey>.Resolve(
            scope == PermissionScope.None ? settings.DefaultScope : scope, tenant);
        if (context is null || !user.IsAuthenticated || !user.TryGetId(out TUserKey? id) || !PermissionKeys.IsValid(id))
            return null;

        await using TContext db = await store.OpenAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        PermissionAccess? access = await store.AccessAsync(db, id, context, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return access;
    }
}
