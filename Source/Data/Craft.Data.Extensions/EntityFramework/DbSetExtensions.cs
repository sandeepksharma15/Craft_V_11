using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Microsoft.EntityFrameworkCore;
#pragma warning restore IDE0130 // Namespace does not match folder structure

public static class DbSetExtensions
{
    #region Public Methods

    /// <summary>
    /// Retrieves a single legacy anonymous query filter; named filters are not supported.
    /// </summary>
    public static Expression<Func<T, bool>>? GetQueryFilter<T>(this DbSet<T> dbSet) where T : class
    {
        ArgumentNullException.ThrowIfNull(dbSet);

        IModel model = dbSet.GetService<IModel>();
        IEntityType? entityType = model.FindEntityType(typeof(T));
        IReadOnlyCollection<IQueryFilter>? declaredFilters = entityType?.GetRootType().GetDeclaredQueryFilters();

        if (declaredFilters is null || declaredFilters.Count == 0)
            return null;

        if (declaredFilters.Count != 1 || !declaredFilters.Single().IsAnonymous
            || declaredFilters.Single().Expression is not Expression<Func<T, bool>> expression)
            throw new NotSupportedException("This helper supports only a single anonymous filter on the requested entity type.");

        return expression;
    }

    /// <summary>
    /// Rewrites a legacy anonymous filter in trusted application code. Never use for tenant or authorization filters.
    /// </summary>
    public static IQueryable<T> RemoveFromQueryFilter<T>(this DbSet<T> dbSet, Expression<Func<T, bool>> condition) where T : class
    {
        ArgumentNullException.ThrowIfNull(dbSet);
        ArgumentNullException.ThrowIfNull(condition);

        Expression<Func<T, bool>>? queryFilter = dbSet.GetQueryFilter();

        if (queryFilter is null)
            return dbSet;

        IModel model = dbSet.GetService<IModel>();
        IEntityType? root = model.FindEntityType(typeof(T))?.GetRootType();
        if (model.GetEntityTypes().Any(entity => entity != root && entity.GetDeclaredQueryFilters().Count > 0))
            throw new NotSupportedException("Rewriting an anonymous filter is not supported when another entity has a query filter.");

        Expression<Func<T, bool>>? newQueryFilter = queryFilter.RemoveCondition(condition);

        return newQueryFilter is null
            ? dbSet.IgnoreQueryFilters()
            : dbSet.IgnoreQueryFilters().Where(newQueryFilter);
    }

    #endregion Public Methods
}
