using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Components;

public sealed class Grid : LayoutElement
{
    [Parameter] public int Columns { get; set; } = 1;
    [Parameter] public int Gap { get; set; }

    protected override string LayoutStyle
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(Columns, 1);
            return $"display:grid;grid-template-columns:repeat({Columns},minmax(0,1fr));gap:{ValidateGap(Gap)}px;";
        }
    }
}
