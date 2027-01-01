using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public sealed class CraftGridColumn<TEntity> : ComponentBase where TEntity : class
{
    #region Fields

    private Func<TEntity, object?>? _getter;
    private string? _path;

    #endregion

    #region Properties

    [CascadingParameter] private List<CraftGridColumn<TEntity>>? Columns { get; set; }
    [Parameter] public Expression<Func<TEntity, object?>>? PropertyExpression { get; set; }
    [Parameter] public string? Field { get; set; }
    [Parameter] public string? Title { get; set; }
    [Parameter] public CultureInfo? Culture { get; set; }
    [Parameter] public string? Format { get; set; }
    [Parameter] public RenderFragment<TEntity>? Template { get; set; }
    [Parameter] public bool Visible { get; set; } = true;
    [Parameter] public bool Hideable { get; set; } = true;
    [Parameter] public bool Exportable { get; set; } = true;
    [Parameter] public Func<TEntity, string>? ExportValue { get; set; }
    [Parameter] public bool? ShowInCardView { get; set; }
    [Parameter] public CardFieldType? CardFieldType { get; set; }
    [Parameter] public bool Groupable { get; set; }
    [Parameter] public bool Sortable { get; set; }
    [Parameter] public bool Searchable { get; set; }
    [Parameter] public bool Filterable { get; set; }
    [Parameter] public GridSortDirection? DefaultSort { get; set; }
    [Parameter] public int SortOrder { get; set; }
    [Parameter] public string? Width { get; set; }
    [Parameter] public Alignment Alignment { get; set; }

    internal Type PropertyType { get; private set; } = typeof(object);
    internal Type ValueType => Nullable.GetUnderlyingType(PropertyType) ?? PropertyType;
    internal bool CanFilter => (Filterable || Searchable) && GridValues.Operators(PropertyType).Any();

    internal bool CardVisible => ShowInCardView ?? (CardFieldType.HasValue
        ? CardFieldType != CSS.CardFieldType.Id
        : !string.Equals(_path, "Id", StringComparison.OrdinalIgnoreCase));

    internal string Key => Field ?? _path ?? Title!;
    internal string Heading => Title ?? Key;
    internal string Align => Alignment.ToString().ToLowerInvariant();

    #endregion

    #region Methods

    protected override void OnParametersSet()
    {
        if (Columns is null)
            throw new InvalidOperationException("Place the column inside a CraftGrid of the same entity type.");

        if (PropertyExpression is null)
        {
            _path = null;
            _getter = null;

            if (Template is null || Sortable || Searchable || Filterable)
                throw new InvalidOperationException("Template-only columns require a template and cannot query a property.");
        }
        else
        {
            Expression? node = PropertyExpression.Body;
            if (node is UnaryExpression { NodeType: ExpressionType.Convert } convert)
                node = convert.Operand;

            PropertyType = node.Type;
            Stack<string> names = [];
            while (node is MemberExpression member)
            {
                names.Push(member.Member.Name);
                node = member.Expression;
            }

            if (names.Count == 0 || node != PropertyExpression.Parameters[0])
                throw new ArgumentException("Use a member path for PropertyExpression and a Template for computed values.");

            string path = string.Join('.', names);
            if (_path != path)
            {
                _getter = PropertyExpression.Compile();
                _path = path;
            }
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(Key);
        if (Columns.Any(column => column.Key == Key))
            throw new InvalidOperationException($"Duplicate grid field '{Key}'. Supply a unique Field alias.");

        Columns.Add(this);
    }

    internal object? Value(TEntity item) => _getter?.Invoke(item);

    internal string Text(TEntity item) => Value(item) switch
    {
        IFormattable value => value.ToString(Format, Culture ?? CultureInfo.CurrentCulture),
        object value => value.ToString() ?? string.Empty,
        _ => string.Empty
    };

    #endregion
}
