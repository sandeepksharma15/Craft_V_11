using System.Linq.Expressions;

namespace Craft.QuerySpec;

public interface IFilterGroupBuilder<T> where T : class
{
    IFilterGroupBuilder<T> Where(string field, object? value = null, FilterOperator operation = FilterOperator.Equal);

    IFilterGroupBuilder<T> Where<TValue>(Expression<Func<T, TValue>> field, object? value = null,
        FilterOperator operation = FilterOperator.Equal);

    IFilterGroupBuilder<T> Group(FilterLogic logic, Action<IFilterGroupBuilder<T>> configure);

    FilterGroup Build();

    void Clear();
}
