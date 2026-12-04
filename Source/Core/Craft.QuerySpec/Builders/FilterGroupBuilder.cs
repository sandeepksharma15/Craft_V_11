using System.Linq.Expressions;
using System.Text.Json;

namespace Craft.QuerySpec;

/// <summary>A mutable client builder; Build returns an independent, read-only snapshot.</summary>
public sealed class FilterGroupBuilder<T> : IFilterGroupBuilder<T> where T : class
{
    #region Fields

    private readonly FilterLogic _logic;
    private readonly List<QueryFilter> _filters = [];
    private readonly List<FilterGroup> _groups = [];

    #endregion

    #region Constructors

    public FilterGroupBuilder(FilterLogic logic = FilterLogic.And)
    {
        if (!Enum.IsDefined(logic))
            throw new ArgumentOutOfRangeException(nameof(logic));

        _logic = logic;
    }

    #endregion

    #region Methods

    public IFilterGroupBuilder<T> Where(string field, object? value = null,
        FilterOperator operation = FilterOperator.Equal)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        if (!Enum.IsDefined(operation))
            throw new ArgumentOutOfRangeException(nameof(operation));

        _filters.Add(new QueryFilter(field, operation, JsonSerializer.SerializeToElement(value)));
        return this;
    }

    public IFilterGroupBuilder<T> Where<TValue>(Expression<Func<T, TValue>> field, object? value = null,
        FilterOperator operation = FilterOperator.Equal)
        => Where(QueryField.Path(field), value, operation);

    public IFilterGroupBuilder<T> Group(FilterLogic logic, Action<IFilterGroupBuilder<T>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        FilterGroupBuilder<T> child = new(logic);
        configure(child);
        _groups.Add(child.Build());
        return this;
    }

    public FilterGroup Build()
        => new()
        {
            Logic = _logic,
            Filters = Array.AsReadOnly(_filters.ToArray()),
            Groups = Array.AsReadOnly(_groups.ToArray())
        };

    public void Clear()
    {
        _filters.Clear();
        _groups.Clear();
    }

    #endregion
}
