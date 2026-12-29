using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    private sealed record ViewSettings(int PageSize, string[] Hidden, GridSort? Sort);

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

        _hidden.RemoveWhere(key => !AllowColumnChooser || !available.Any(c => c.Key == key && c.Hideable));
        _visible = [.. available.Where(c => !_hidden.Contains(c.Key))];

        if (_visible.Length == 0)
        {
            _hidden.Clear();
            _visible = available;
        }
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
            ViewSettings settings = new(PageSize, [.. _hidden], _sort);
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
