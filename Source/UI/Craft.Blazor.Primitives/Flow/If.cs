using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

public sealed class If : ComponentBase
{
    [Parameter, EditorRequired]
    public bool Condition { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public RenderFragment? Then { get; set; }

    [Parameter]
    public RenderFragment? Else { get; set; }

    protected override void OnParametersSet()
    {
        if (ChildContent is not null && Then is not null)
            throw new InvalidOperationException("Specify either ChildContent or Then, not both.");
    }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Condition)
            builder.AddContent(0, Then ?? ChildContent);
        else
            builder.AddContent(1, Else);
    }
}
