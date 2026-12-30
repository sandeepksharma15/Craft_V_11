using System.Linq.Expressions;
using Craft.Core.Pagination;

namespace Craft.Blazor.Application;

/// <summary>Composes provider-side sorting and paging using host-approved expressions.</summary>
public sealed class GridQuery<TEntity>(IQueryable<TEntity> source)
{
    private IOrderedQueryable<TEntity>? _ordered;

    public void Sort<TKey>(Expression<Func<TEntity, TKey>> key, bool descending = false)
    {
        _ordered = _ordered is null
            ? descending ? source.OrderByDescending(key) : source.OrderBy(key)
            : descending ? _ordered.ThenByDescending(key) : _ordered.ThenBy(key);
    }

    public IQueryable<TEntity> Window(PageInfo page)
    {
        if (_ordered is null)
            throw new InvalidOperationException("Specify a stable sort before paging.");

        if (page.PageSize > 250 || page.Offset > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(page));

        return _ordered.Skip((int)page.Offset).Take(page.PageSize);
    }
}
