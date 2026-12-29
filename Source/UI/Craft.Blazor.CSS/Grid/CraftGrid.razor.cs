using Craft.Core.Pagination;
using Craft.Utilities.Builders;
using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity> where TEntity : class
{
    #region Fields

    private GridCondition[] _conditions = [];
    private bool _matchAny;
    private readonly Dictionary<string, string> _filters = [];
    private readonly HashSet<object> _expanded = [];
    private HashSet<object> _selected = [];
    private readonly List<CraftGridColumn<TEntity>> _columns = [];
    private CraftGridColumn<TEntity>[] _visible = [];
    private CraftGridColumn<TEntity>? _nameColumn;
    private CancellationTokenSource? _pending;
    private Page<TEntity>? _result;
    private GridRequest? _request;
    private GridSort? _sort;
    private GridProvider<TEntity>? _previousProvider;
    private IReadOnlyList<TEntity>? _previousItems;
    private bool _failed;
    private bool _disposed;
    private string _search = string.Empty;

    #endregion

    #region Parameters

    [Parameter] public IReadOnlyList<TEntity>? Items { get; set; }
    [Parameter] public GridProvider<TEntity>? ItemsProvider { get; set; }
    [Parameter] public Func<TEntity, object>? ItemKey { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public RenderFragment? Toolbar { get; set; }
    [Parameter] public RenderFragment<TEntity>? RowActions { get; set; }
    [Parameter] public RenderFragment<TEntity>? RowDetails { get; set; }
    [Parameter] public RenderFragment? EmptyContent { get; set; }
    [Parameter] public RenderFragment? LoadingContent { get; set; }
    [Parameter] public string Title { get; set; } = "Records";
    [Parameter] public bool ShowCardViewOnSmallScreens { get; set; } = true;
    [Parameter] public bool Dense { get; set; }
    [Parameter] public bool Striped { get; set; } = true;
    [Parameter] public bool Hover { get; set; } = true;
    [Parameter] public bool FixedHeader { get; set; }
    [Parameter] public string? Height { get; set; }
    [Parameter] public bool Virtualize { get; set; }
    [Parameter] public float ItemSize { get; set; } = 48;
    [Parameter] public bool EnablePagination { get; set; } = true;
    [Parameter] public int InitialPageSize { get; set; } = 10;
    [Parameter] public int[] PageSizeOptions { get; set; } = [10, 25, 50, 100];
    [Parameter] public bool AllowAdvancedFilters { get; set; }
    [Parameter] public bool ShowSearch { get; set; } = true;
    [Parameter] public string SearchPlaceholder { get; set; } = "Search…";
    [Parameter] public bool AllowRefresh { get; set; } = true;
    [Parameter] public bool ShowActions { get; set; } = true;
    [Parameter] public bool AllowAdd { get; set; }
    [Parameter] public bool AllowView { get; set; }
    [Parameter] public bool AllowEdit { get; set; }
    [Parameter] public bool AllowDelete { get; set; }
    [Parameter] public bool AllowExport { get; set; }
    [Parameter] public bool Selectable { get; set; }
    [Parameter] public IReadOnlyCollection<object>? SelectedKeys { get; set; }
    [Parameter] public EventCallback<IReadOnlyCollection<object>> SelectedKeysChanged { get; set; }
    [Parameter] public string AddButtonText { get; set; } = "Add";
    [Parameter] public string NoRecordsMessage { get; set; } = "No records to display";
    [Parameter] public string LoadingMessage { get; set; } = "Loading…";
    [Parameter] public EventCallback OnAdd { get; set; }
    [Parameter] public EventCallback<TEntity> OnView { get; set; }
    [Parameter] public EventCallback<TEntity> OnEdit { get; set; }
    [Parameter] public EventCallback<TEntity> OnDelete { get; set; }
    [Parameter] public EventCallback<ExportFormat> OnExport { get; set; }
    [Parameter] public EventCallback<Page<TEntity>> OnDataLoaded { get; set; }
    [Parameter] public EventCallback<Exception> OnLoadError { get; set; }

    #endregion

    #region Properties

    public long CurrentPage { get; private set; } = 1;
    public int PageSize { get; private set; }
    public long TotalCount => _result?.Pagination.TotalCount ?? 0;
    public GridRequest? CurrentRequest => _request;
    protected virtual GridProvider<TEntity>? Provider => ItemsProvider;
    protected void InvalidateSource() => _request = null;

    private bool HasActions => ShowActions && (AllowView || AllowEdit || EditFields is not null || AllowDelete || RowActions is not null);
    private int ColumnCount => _visible.Length + (Selectable ? 1 : 0) + (HasActions ? 1 : 0) + (RowDetails is null ? 0 : 1);
    private CssBuilder Classes => CssBuilder.Default("craft-data-grid")
        .AddClass("craft-data-grid--responsive", ShowCardViewOnSmallScreens)
        .AddClass("craft-data-grid--dense", Dense)
        .AddClass("craft-data-grid--striped", Striped)
        .AddClass("craft-data-grid--hover", Hover)
        .AddClass("craft-data-grid--fixed", FixedHeader);

    #endregion

    #region Lifecycle

    protected override void OnInitialized()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(InitialPageSize);
        PageSize = InitialPageSize;
    }

    protected override void OnParametersSet()
    {
        if ((Items is null) == (Provider is null))
            throw new InvalidOperationException("Supply exactly one grid source.");

        if (EditFields is not null && (CreateDraft is null || !OnSave.HasDelegate || ItemKey is null))
            throw new InvalidOperationException("Inline editing requires CreateDraft, OnSave and ItemKey.");

        if (OnBatch.HasDelegate && (!Selectable || ItemKey is null))
            throw new InvalidOperationException("Batch actions require Selectable and ItemKey.");

        if (Provider is not null && !EnablePagination && !Virtualize)
            throw new InvalidOperationException("Providers require paging or virtualization.");

        if (RemoteScroll && ItemKey is null)
            throw new InvalidOperationException("Provide a stable ItemKey for remote scrolling.");

        if (RemoteScroll && Summary is not null)
            throw new InvalidOperationException("Remote scrolling requires server-side totals outside the grid.");

        if (RemoteScroll && _scope == ExportScope.Page)
            _scope = ExportScope.All;

        if (EditFields is null)
            CancelEdit();

        if (Virtualize && (RowDetails is not null || EditFields is not null || !float.IsFinite(ItemSize) || ItemSize <= 0))
            throw new InvalidOperationException("Virtual rows require a positive ItemSize and no expandable details or inline editing.");

        if (_loadedKey is not null && _loadedKey != StorageKey)
        {
            RestoreDefaults();
            _loadedKey = null;
        }

        if (!Selectable && _scope == ExportScope.Selected)
            _scope = ExportScope.All;

        if (DocumentWriter is null && !OnExport.HasDelegate)
            _format = ExportFormat.Csv;

        if (SelectedKeys is not null)
            _selected = [.. SelectedKeys];

        if (_previousProvider != Provider || !ReferenceEquals(_previousItems, Items))
        {
            _previousItems = Items;
            _previousProvider = Provider;
            _request = null;
        }
    }

    private Task PrepareAsync()
    {
        ResolveColumns();
        if (GroupColumn is null || Virtualize)
        {
            _groupKey = null;
            _collapsed.Clear();
        }

        _nameColumn = _visible.FirstOrDefault(c => c.CardFieldType == CardFieldType.Title && c.PropertyExpression is not null)
            ?? _visible.FirstOrDefault(c => c.CardVisible && c.PropertyExpression is not null);

        foreach (string key in _filters.Keys.Where(key => !_visible.Any(c => c.Key == key && c.Filterable)).ToArray())
            _filters.Remove(key);

        if (_sort is not null && !_visible.Any(c => c.Key == _sort.Field && c.Sortable))
            _sort = null;

        if (!ShowSearch || !_visible.Any(c => c.Searchable))
            _search = string.Empty;

        _conditions = [.. _conditions.Where(condition => AllowAdvancedFilters && _visible.Any(c =>
            c.Key == condition.Field && c.CanFilter && GridValues.Operators(c.PropertyType).Contains(condition.Operator)))];

        GridRequest query = CreateRequest();
        if (_request is not null && query.Search == _request.Search && query.Page == _request.Page
            && query.PageSize == _request.PageSize && query.Filters.SequenceEqual(_request.Filters)
            && query.Conditions.SequenceEqual(_request.Conditions) && query.MatchAny == _request.MatchAny
            && query.SearchFields.SequenceEqual(_request.SearchFields) && query.Sort.SequenceEqual(_request.Sort))
            return Task.CompletedTask;

        return LoadAsync(query);
    }

    public void Dispose()
    {
        _disposed = true;
        _exporting?.Cancel();
        _pending?.Cancel();
        _pending = null;
        GC.SuppressFinalize(this);
    }

    #endregion

    #region Data

    private GridRequest CreateRequest()
    {
        GridSort[] order = _sort is not null ? [_sort] : [.. _columns
            .Where(c => c.Sortable && c.DefaultSort.HasValue)
            .OrderBy(c => c.SortOrder)
            .Select(c => new GridSort(c.Key, c.DefaultSort == GridSortDirection.Descending))];

        int size = EnablePagination || RemoteScroll ? PageSize : Math.Max(1, Items!.Count);
        return new GridRequest(EnablePagination ? CurrentPage : 1, size, _search,
            _columns.Where(c => _visible.Contains(c) && c.Searchable).Select(c => c.Key).ToArray(),
            new Dictionary<string, string>(_filters), order) { Conditions = _conditions, MatchAny = _matchAny };
    }

    private async Task LoadAsync(GridRequest request)
    {
        if (_disposed)
            return;

        _exporting?.Cancel();
        using CancellationTokenSource load = new();
        CancellationTokenSource? previous = _pending;
        _pending = load;
        _request = request;
        _result = null;
        _failed = false;
        previous?.Cancel();

        try
        {
            Page<TEntity> result = Provider is { } provider
                ? await provider(request, load.Token)
                : GetLocalPage(request);

            if (_pending != load)
                return;

            if (result.Pagination.CurrentPage != request.Page || result.Pagination.PageSize != request.PageSize)
                throw new InvalidOperationException("The provider returned a different page or size.");

            if (RemoteScroll && (result.Pagination.TotalCount > int.MaxValue
                || result.Items.Count != Math.Min(request.PageSize, result.Pagination.TotalCount)))
                throw new InvalidOperationException("Remote scrolling requires a complete first page and a count that fits Int32.");

            long last = Math.Max(1, result.Pagination.TotalPages);
            if (request.Page > last)
            {
                CurrentPage = last;
                await LoadAsync(request with { Page = last });
                return;
            }

            _result = result;
        }
        catch (Exception) when (_pending != load || load.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            _failed = true;
            await OnLoadError.InvokeAsync(exception);
            return;
        }
        finally
        {
            if (_pending == load)
                _pending = null;
        }

        await OnDataLoaded.InvokeAsync(_result);
    }

    private Page<TEntity> GetLocalPage(GridRequest request)
    {
        Dictionary<string, CraftGridColumn<TEntity>> fields = _columns.ToDictionary(c => c.Key);
        IEnumerable<TEntity> rows = Items!;

        if (request.Search.Length > 0)
            rows = rows.Where(row => request.SearchFields.Any(field =>
                fields[field].Text(row).Contains(request.Search, StringComparison.CurrentCultureIgnoreCase)));

        foreach ((string field, string value) in request.Filters)
            rows = rows.Where(row => fields[field].Text(row).Contains(value, StringComparison.CurrentCultureIgnoreCase));

        if (request.Conditions.Count > 0)
        {
            rows = rows.Where(row => request.MatchAny
                ? request.Conditions.Any(rule => rule.Matches(fields[rule.Field].Value(row)))
                : request.Conditions.All(rule => rule.Matches(fields[rule.Field].Value(row))));
        }

        IOrderedEnumerable<TEntity>? ordered = null;
        foreach (GridSort sort in request.Sort)
        {
            Func<TEntity, object?> selector = fields[sort.Field].Value;
            if (ordered is null)
                ordered = sort.Descending ? rows.OrderByDescending(selector) : rows.OrderBy(selector);
            else
                ordered = sort.Descending ? ordered.ThenByDescending(selector) : ordered.ThenBy(selector);
        }

        TEntity[] matches = (ordered ?? rows).ToArray();
        PageInfo info = new(request.Page, request.PageSize, matches.Length);
        TEntity[] page = info.Offset >= matches.Length ? [] : [.. matches.Skip((int)info.Offset).Take(info.PageSize)];
        return new Page<TEntity>(page, info);
    }

    #endregion

    #region Commands

    public async Task RefreshAsync()
    {
        Task load = LoadAsync(CreateRequest());
        await InvokeAsync(StateHasChanged);
        await load;
        if (!_disposed)
            await InvokeAsync(StateHasChanged);
    }

    public Task GoToPageAsync(long page)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        CurrentPage = page;
        return RefreshAsync();
    }

    public Task ChangePageSizeAsync(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        PageSize = size;
        return GoToPageAsync(1);
    }

    private Task ApplyConditionsAsync(GridCondition[] conditions)
    {
        _conditions = conditions;
        return GoToPageAsync(1);
    }

    private Task MatchAnyAsync(bool any)
    {
        _matchAny = any;
        return GoToPageAsync(1);
    }

    private Task SearchAsync(ChangeEventArgs args)
    {
        _search = args.Value?.ToString()?.Trim() ?? string.Empty;
        return GoToPageAsync(1);
    }

    private Task FilterAsync(string field, ChangeEventArgs args)
    {
        string value = args.Value?.ToString()?.Trim() ?? string.Empty;
        if (value.Length == 0)
            _filters.Remove(field);
        else
            _filters[field] = value;

        return GoToPageAsync(1);
    }

    private string SortState(string key) => _request?.Sort.FirstOrDefault() is { } sort && sort.Field == key
        ? sort.Descending ? "descending" : "ascending"
        : "none";

    private Task SortAsync(string key)
    {
        _sort = new GridSort(key, SortState(key) == "ascending");
        return GoToPageAsync(1);
    }

    private string RowName(TEntity row) => _nameColumn?.Text(row) ?? Key(row).ToString() ?? Title;

    private object Key(TEntity row) => ItemKey?.Invoke(row) ?? row;

    private void ToggleDetails(object key)
    {
        if (!_expanded.Add(key))
            _expanded.Remove(key);
    }

    private async Task SelectAsync(IEnumerable<TEntity> rows, bool selected)
    {
        foreach (TEntity row in rows)
        {
            if (selected)
                _selected.Add(Key(row));
            else
                _selected.Remove(Key(row));
        }

        await SelectedKeysChanged.InvokeAsync(_selected.ToArray());
    }

    #endregion
}
