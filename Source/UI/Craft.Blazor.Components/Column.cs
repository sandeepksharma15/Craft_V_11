using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Components;

public sealed class Column : LayoutElement
{
    [Parameter] public int Span { get; set; } = 1;

    protected override string LayoutStyle
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(Span, 1);
            return $"grid-column:span {Span};";
        }
    }
}
