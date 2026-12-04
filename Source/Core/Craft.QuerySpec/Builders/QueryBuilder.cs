using System.Linq.Expressions;
using System.Text.Json;

namespace Craft.QuerySpec;

/// <summary>Builds the serializable request. Member selectors use case-sensitive member paths as aliases.</summary>
public sealed class QueryBuilder<T> : IQueryBuilder<T> where T : class
{
    #region Fields

    private readonly FilterGroupBuilder<T> _filter = new();
    private readonly Dictionary<int, List<QueryFilter>> _search = [];
    private readonly List<QuerySort> _sort = [];
    private long _page = 1;
    private int _pageSize = 20;
    private bool _includeDetails;

    #endregion

    #region Methods

    public IQueryBuilder<T> Where(string field, object? value = null,
        FilterOperator operation = FilterOperator.Equal)
    {
        _filter.Where(field, value, operation);
        return this;
    }

    public IQueryBuilder<T> Where<TValue>(Expression<Func<T, TValue>> field, object? value = null,
        FilterOperator operation = FilterOperator.Equal)
        => Where(QueryField.Path(field), value, operation);

    public IQueryBuilder<T> Group(FilterLogic logic, Action<IFilterGroupBuilder<T>> configure)
    {
        _filter.Group(logic, configure);
        return this;
    }

    /// <summary>Terms in one group are ORed; different groups and ordinary filters are ANDed.</summary>
    public IQueryBuilder<T> Search(string field, string pattern, int searchGroup = 1,
        string? escapeCharacter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentNullException.ThrowIfNull(pattern);
        if (!QueryFunctions.IsValidEscape(escapeCharacter))
            throw new ArgumentException("Use a single non-surrogate escape character.", nameof(escapeCharacter));

        if (!QueryFunctions.IsValidPattern(pattern, escapeCharacter))
            throw new ArgumentException("The pattern ends with an incomplete escape sequence.", nameof(pattern));

        if (!_search.TryGetValue(searchGroup, out List<QueryFilter>? terms))
        {
            terms = [];
            _search.Add(searchGroup, terms);
        }

        terms.Add(new QueryFilter(field, FilterOperator.Like, JsonSerializer.SerializeToElement(pattern))
        {
            EscapeCharacter = escapeCharacter
        });
        return this;
    }

    public IQueryBuilder<T> Search(Expression<Func<T, string?>> field, string pattern, int searchGroup = 1,
        string? escapeCharacter = null)
        => Search(QueryField.Path(field), pattern, searchGroup, escapeCharacter);

    public IQueryBuilder<T> OrderBy(string field, bool descending = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        if (_sort.Any(sort => sort.Field == field))
            throw new ArgumentException("The field already has a sort order.", nameof(field));

        _sort.Add(new QuerySort(field, descending));
        return this;
    }

    public IQueryBuilder<T> OrderBy<TValue>(Expression<Func<T, TValue>> field, bool descending = false)
        => OrderBy(QueryField.Path(field), descending);

    public IQueryBuilder<T> SetPage(long page, int pageSize = 20)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        if (page - 1 > int.MaxValue / pageSize)
            throw new ArgumentOutOfRangeException(nameof(page), "EF offset exceeds Int32.MaxValue.");

        _page = page;
        _pageSize = pageSize;
        return this;
    }

    public IQueryBuilder<T> WithDetails(bool includeDetails = true)
    {
        _includeDetails = includeDetails;
        return this;
    }

    public QueryRequest Build()
    {
        FilterGroup filter = _filter.Build();
        FilterGroup[] groups = [.. filter.Groups, .. _search.OrderBy(pair => pair.Key).Select(pair => new FilterGroup
        {
            Logic = FilterLogic.Or,
            Filters = Array.AsReadOnly(pair.Value.ToArray())
        })];

        return new QueryRequest
        {
            Filter = filter with { Groups = Array.AsReadOnly(groups) },
            Sort = Array.AsReadOnly(_sort.ToArray()),
            Page = _page,
            PageSize = _pageSize,
            IncludeDetails = _includeDetails
        };
    }

    public void Clear()
    {
        _filter.Clear();
        _search.Clear();
        _sort.Clear();
        _page = 1;
        _pageSize = 20;
        _includeDetails = false;
    }

    #endregion
}
