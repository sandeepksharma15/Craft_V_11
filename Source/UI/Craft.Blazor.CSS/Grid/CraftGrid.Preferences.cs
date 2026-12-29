using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    private sealed record ViewSettings(int PageSize, string[] Hidden, GridSort? Sort,
        string[]? Order = null, Dictionary<string, int>? Widths = null, int Frozen = 0);

    private readonly HashSet<string> _hidden = [];
    private string? _loadedKey;
    private string? _viewMessage;

    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Parameter] public bool AllowColumnChooser { get; set; }
    [Parameter] public string? PreferenceKey { get; set; }

    private string? StorageKey => string.IsNullOrWhiteSpace(PreferenceKey)
        ? null : $"craft.grid.v1:{PreferenceKey}";

    private void ResolveColumns()
    {
        CraftGridColumn<TEntity>[] available = [.. _columns.Where(c => c.Visible)];
        if (available.Length == 0)
            throw new InvalidOperationException("Define at least one visible CraftGridColumn.");

        if (AllowColumnLayout && _order.Count > 0)
            available = [.. available.OrderBy(c => _order.Contains(c.Key) ? _order.IndexOf(c.Key) : int.MaxValue)];

        _hidden.RemoveWhere(key => !AllowColumnChooser || !available.Any(c => c.Key == key && c.Hideable));
        _visible = [.. available.Where(c => !_hidden.Contains(c.Key))];

        if (_visible.Length == 0)
        {
            _hidden.Clear();
            _visible = available;
        }

        _frozen = Math.Clamp(_frozen, 0, _visible.Length - 1);
    }

    private void ToggleColumn(string key)
    {
        if (!_hidden.Remove(key) && _visible.Length > 1 && _visible.Any(c => c.Key == key && c.Hideable))
            _hidden.Add(key);

        _exporting?.Cancel();
        if (_filters.ContainsKey(key) || _conditions.Any(c => c.Field == key) || _search.Length > 0 || _sort?.Field == key)
            CurrentPage = 1;

        _viewMessage = null;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        string? key = StorageKey;
        if (key == _loadedKey)
            return;

        _loadedKey = key;
        if (key is null)
            return;

        try
        {
            string? json = await JS.InvokeAsync<string?>("localStorage.getItem", key);
            if (_disposed || key != StorageKey || json is null)
                return;

            if (json.Length > 16384 || JsonSerializer.Deserialize<ViewSettings>(json) is not { Hidden: not null } saved)
                throw new JsonException();

            if (saved.PageSize > 0 && (saved.PageSize == InitialPageSize || PageSizeOptions.Contains(saved.PageSize)))
                PageSize = saved.PageSize;

            _hidden.UnionWith(saved.Hidden);
            _sort = saved.Sort;
            if (AllowColumnLayout)
            {
                _order.AddRange((saved.Order ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct());
                foreach ((string field, int width) in saved.Widths ?? [])
                    _widths[field] = Math.Clamp(width, 100, 600);

                _frozen = saved.Frozen;
            }
            CurrentPage = 1;
        }
        catch (Exception error) when (error is JSException or JsonException or OperationCanceledException)
        {
            _viewMessage = "Saved view unavailable. Using the default view.";
        }

        if (!_disposed)
            StateHasChanged();
    }

    private async Task SaveViewAsync()
    {
        try
        {
            ViewSettings settings = new(PageSize, [.. _hidden], _sort, [.. _order], _widths, _frozen);
            await JS.InvokeVoidAsync("localStorage.setItem", StorageKey, JsonSerializer.Serialize(settings));
            _viewMessage = "View saved in this browser.";
        }
        catch (Exception error) when (error is JSException or OperationCanceledException)
        {
            _viewMessage = "This browser could not save the view.";
        }
    }

    private void RestoreDefaults()
    {
        _hidden.Clear();
        _order.Clear();
        _widths.Clear();
        _frozen = 0;
        _sort = null;
        PageSize = InitialPageSize;
        CurrentPage = 1;
        _viewMessage = null;
    }

    private async Task ResetViewAsync()
    {
        RestoreDefaults();
        if (StorageKey is null)
            return;

        try
        {
            await JS.InvokeVoidAsync("localStorage.removeItem", StorageKey);
            _viewMessage = "View reset.";
        }
        catch (Exception error) when (error is JSException or OperationCanceledException)
        {
            _viewMessage = "View reset for this session only.";
        }
    }
}
