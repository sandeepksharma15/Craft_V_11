using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

/// <summary>Renders an integer range with an inclusive start and exclusive end.</summary>
public sealed class For : ComponentBase
{
    [Parameter]
    public int Start { get; set; }

    [Parameter, EditorRequired]
    public int EndExclusive { get; set; }

    [Parameter]
    public int Step { get; set; } = 1;

    [Parameter, EditorRequired]
    public RenderFragment<int>? ChildContent { get; set; }

    protected override void OnParametersSet()
    {
        if (Step == 0)
            throw new ArgumentOutOfRangeException(nameof(Step), "Step must not be zero.");
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (ChildContent is not { } template)
            return;

        // One region for the repeated template preserves the native sibling key scope.
        builder.OpenRegion(0);
        for (long index = Start; Step > 0 ? index < EndExclusive : index > EndExclusive; index += Step)
            template((int)index)(builder);
        builder.CloseRegion();
    }
}
