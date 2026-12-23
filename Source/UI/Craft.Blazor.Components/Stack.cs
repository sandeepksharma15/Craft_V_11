using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Components;

public sealed class Stack : LayoutElement
{
    [Parameter] public int Gap { get; set; }

    protected override string LayoutStyle => $"display:flex;flex-direction:column;gap:{ValidateGap(Gap)}px;";
}
