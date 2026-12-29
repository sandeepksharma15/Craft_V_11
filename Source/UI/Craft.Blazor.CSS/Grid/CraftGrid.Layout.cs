using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    private readonly Dictionary<string, int> _widths = [];
    private readonly List<string> _order = [];
    private int _frozen;

    [Parameter] public bool AllowColumnLayout { get; set; }

    private string? TableStyle => AllowColumnLayout
        ? $"--craft-grid-width:{_visible.Sum(WidthOf) + (Selectable ? 100 : 0) + (RowDetails is null ? 0 : 100) + (HasActions ? 180 : 0)}px"
        : null;

    private int WidthOf(CraftGridColumn<TEntity> column)
    {
        if (_widths.TryGetValue(column.Key, out int width))
            return width;

        return column.Width is { } value && value.EndsWith("px", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(value[..^2], out int pixels) ? Math.Clamp(pixels, 100, 600) : 180;
    }

    private string? FrozenOffset(CraftGridColumn<TEntity> column)
    {
        if (!AllowColumnLayout || _frozen == 0)
            return null;

        int index = Array.IndexOf(_visible, column);
        return index < _frozen ? $"{_visible.Take(index).Sum(WidthOf)}px" : null;
    }

    private void Resize(CraftGridColumn<TEntity> column, ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), out int width))
            _widths[column.Key] = Math.Clamp(width, 100, 600);

        _viewMessage = null;
    }

    private void MoveColumn(int index, int delta)
    {
        int target = index + delta;
        if (target < 0 || target >= _visible.Length)
            return;

        _order.Clear();
        _order.AddRange(_visible.Select(column => column.Key));
        (_order[index], _order[target]) = (_order[target], _order[index]);
        _viewMessage = null;
        _exporting?.Cancel();
    }
}
