using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public abstract class CraftHierarchyBase<TItem> : CraftNavigationBase
{
    protected sealed record Row(TItem Item, string Key, int Level, int Position, int Count, bool Branch, bool Expanded);

    private HashSet<string> _expanded = [];
    private string? _selected;

    [Parameter, EditorRequired] public string Label { get; set; } = string.Empty;
    [Parameter, EditorRequired] public IReadOnlyList<TItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public Func<TItem, string> ItemKey { get; set; } = default!;
    [Parameter, EditorRequired] public Func<TItem, string> ItemText { get; set; } = default!;
    [Parameter, EditorRequired] public Func<TItem, IReadOnlyList<TItem>> Children { get; set; } = default!;
    [Parameter] public IReadOnlyCollection<string>? ExpandedKeys { get; set; }
    [Parameter] public EventCallback<IReadOnlyCollection<string>> ExpandedKeysChanged { get; set; }
    [Parameter] public string? SelectedKey { get; set; }
    [Parameter] public EventCallback<string?> SelectedKeyChanged { get; set; }
    [Parameter] public string EmptyText { get; set; } = "No items";

    protected List<Row> Rows { get; } = [];
    protected string? TabStop { get; private set; }
    protected bool Selected(Row row) => row.Key == _selected;

    public override Task SetParametersAsync(ParameterView parameters)
    {
        if (parameters.TryGetValue(nameof(ExpandedKeys), out IReadOnlyCollection<string>? expanded))
            _expanded = [.. expanded ?? []];

        if (parameters.TryGetValue(nameof(SelectedKey), out string? selected))
            _selected = selected;

        return base.SetParametersAsync(parameters);
    }

    protected override void OnParametersSet() => Refresh();

    private void Refresh()
    {
        Rows.Clear();
        HashSet<string> seen = [];
        AddRows(Items, 1, seen);
        TabStop = _selected is not null && seen.Contains(_selected) ? _selected : Rows.FirstOrDefault()?.Key;
    }

    private void AddRows(IReadOnlyList<TItem> items, int level, HashSet<string> seen)
    {
        for (int i = 0; i < items.Count; i++)
        {
            TItem item = items[i];
            string key = ItemKey(item);
            if (string.IsNullOrWhiteSpace(key) || !seen.Add(key))
                throw new InvalidOperationException("Hierarchy keys must be nonempty and unique.");

            IReadOnlyList<TItem> children = Children(item);
            bool expanded = children.Count > 0 && _expanded.Contains(key);
            Rows.Add(new(item, key, level, i + 1, items.Count, children.Count > 0, expanded));

            if (expanded)
                AddRows(children, level + 1, seen);
        }
    }

    protected Task SelectAsync(Row row)
    {
        _selected = row.Key;
        TabStop = row.Key;
        return SelectedKeyChanged.InvokeAsync(row.Key);
    }

    protected Task ToggleAsync(Row row)
    {
        if (!_expanded.Remove(row.Key))
            _expanded.Add(row.Key);

        Refresh();
        return ExpandedKeysChanged.InvokeAsync(_expanded.ToArray());
    }
}
