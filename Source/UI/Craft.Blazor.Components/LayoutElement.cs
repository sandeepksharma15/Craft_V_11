using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Components;

public abstract class LayoutElement : ComponentBase
{
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    protected abstract string LayoutStyle { get; }

    protected sealed override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddMultipleAttributes(1, AdditionalAttributes?.Where(pair =>
            !string.Equals(pair.Key, "style", StringComparison.OrdinalIgnoreCase)));
        string? callerStyle = AdditionalAttributes?.FirstOrDefault(pair =>
            string.Equals(pair.Key, "style", StringComparison.OrdinalIgnoreCase)).Value?.ToString();
        builder.AddAttribute(2, "style", string.Concat(LayoutStyle, callerStyle));
        builder.AddContent(3, ChildContent);
        builder.CloseElement();
    }

    protected static int ValidateGap(int gap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        return gap;
    }
}
