using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

public sealed class ForEach<TItem> : ComponentBase
{
    [Parameter, EditorRequired]
    public IEnumerable<TItem>? Items { get; set; }

    [Parameter, EditorRequired]
    public RenderFragment<TItem>? ItemTemplate { get; set; }

    [Parameter]
    public RenderFragment? EmptyContent { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Items is null)
        {
            builder.AddContent(1, EmptyContent);
            return;
        }

        using IEnumerator<TItem> items = Items.GetEnumerator();
        if (!items.MoveNext())
        {
            builder.AddContent(1, EmptyContent);
            return;
        }

        if (ItemTemplate is not { } template)
            return;

        // Use a single enumeration and one sibling key scope for the repeated template.
        builder.OpenRegion(0);
        do
        {
            template(items.Current)(builder);
        }
        while (items.MoveNext());
        builder.CloseRegion();
    }
}
