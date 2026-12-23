using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

public sealed class Unless : ComponentBase
{
    [Parameter, EditorRequired]
    public bool Condition { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (!Condition)
            builder.AddContent(0, ChildContent);
    }
}
