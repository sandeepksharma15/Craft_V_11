using System.Linq.Expressions;

namespace Craft.QuerySpec;

public interface IQueryBuilder<T> where T : class
{
    IQueryBuilder<T> Where(string field, object? value = null, FilterOperator operation = FilterOperator.Equal);

    IQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> field, object? value = null,
        FilterOperator operation = FilterOperator.Equal);

    IQueryBuilder<T> Group(FilterLogic logic, Action<IFilterGroupBuilder<T>> configure);

    IQueryBuilder<T> Search(string field, string pattern, int searchGroup = 1, string? escapeCharacter = null);

    IQueryBuilder<T> Search(Expression<Func<T, string?>> field, string pattern, int searchGroup = 1,
        string? escapeCharacter = null);

    IQueryBuilder<T> OrderBy(string field, bool descending = false);

    IQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> field, bool descending = false);

    IQueryBuilder<T> SetPage(long page, int pageSize = 20);

    IQueryBuilder<T> WithDetails(bool includeDetails = true);

    QueryRequest Build();

    void Clear();
}
