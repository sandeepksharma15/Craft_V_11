using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.Primitives;

/// <summary>A semantic element that accepts ordinary Razor child content.</summary>
public abstract class ContainerElement : HtmlElement
{
    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    protected override RenderFragment? Content => ChildContent;
}
