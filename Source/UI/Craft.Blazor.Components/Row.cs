using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Components;

public sealed class Row : LayoutElement
{
    [Parameter] public int Gap { get; set; }
    [Parameter] public bool Wrap { get; set; }
    [Parameter] public string Align { get; set; } = "stretch";
    [Parameter] public string Justify { get; set; } = "flex-start";

    protected override string LayoutStyle =>
        $"display:flex;flex-direction:row;gap:{ValidateGap(Gap)}px;flex-wrap:{(Wrap ? "wrap" : "nowrap")};align-items:{Align};justify-content:{Justify};";
}
