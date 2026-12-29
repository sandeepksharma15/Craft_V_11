using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    private TEntity? _draft;
    private object? _editingKey;
    private bool _working;
    private bool _batchFailed;
    private string? _groupKey;
    private readonly HashSet<object?> _collapsed = [];

    [Parameter] public Func<TEntity, TEntity>? CreateDraft { get; set; }
    [Parameter] public RenderFragment<TEntity>? EditFields { get; set; }
    [Parameter] public EventCallback<TEntity> OnSave { get; set; }
    [Parameter] public EventCallback<IReadOnlyCollection<object>> OnBatch { get; set; }
    [Parameter] public string BatchLabel { get; set; } = "Apply to selected";
    [Parameter] public EventCallback<Exception> OnCommandError { get; set; }
    [Parameter] public RenderFragment<IReadOnlyList<TEntity>>? Summary { get; set; }

    private CraftGridColumn<TEntity>? GroupColumn => _visible.FirstOrDefault(c => c.Key == _groupKey && c.Groupable);

    private void BeginEdit(TEntity row)
    {
        if (_working || _draft is not null)
            return;

        TEntity copy = CreateDraft!(row);
        if (copy is null || ReferenceEquals(copy, row))
            throw new InvalidOperationException("CreateDraft must return a separate row instance.");

        _editingKey = Key(row);
        _draft = copy;
    }

    private void CancelEdit()
    {
        _draft = null;
        _editingKey = null;
    }

    private async Task SaveAsync(TEntity draft)
    {
        if (_working || !ReferenceEquals(draft, _draft))
            return;

        _working = true;
        try
        {
            await OnSave.InvokeAsync(draft);
            CancelEdit();
            await RefreshAsync();
        }
        finally
        {
            _working = false;
        }
    }

    private async Task ApplyBatchAsync()
    {
        if (_working || _draft is not null || _selected.Count == 0 || !OnBatch.HasDelegate)
            return;

        _working = true;
        _batchFailed = false;
        object[] keys = [.. _selected];
        try
        {
            await OnBatch.InvokeAsync(keys);
        }
        catch (Exception error)
        {
            _batchFailed = true;
            await OnCommandError.InvokeAsync(error);
            return;
        }
        finally
        {
            _working = false;
        }

        _selected.ExceptWith(keys);
        await SelectedKeysChanged.InvokeAsync(_selected.ToArray());
        await RefreshAsync();
    }

    private void ChangeGroup(ChangeEventArgs args)
    {
        _groupKey = args.Value?.ToString();
        _collapsed.Clear();
    }

    private void ToggleGroup(object? key)
    {
        if (!_collapsed.Remove(key))
            _collapsed.Add(key);
    }
}
