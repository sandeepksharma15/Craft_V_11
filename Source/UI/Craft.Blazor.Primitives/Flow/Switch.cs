using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

public sealed record SwitchCase<TValue>(TValue Value, RenderFragment Content);

/// <summary>Renders the first equal case in declaration order, or the default fragment.</summary>
public sealed class Switch<TValue> : ComponentBase
{
    [Parameter, EditorRequired]
    public TValue Value { get; set; } = default!;

    [Parameter, EditorRequired]
    public IReadOnlyList<SwitchCase<TValue>> Cases { get; set; } = [];

    [Parameter]
    public RenderFragment? DefaultContent { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        for (int index = 0; index < Cases.Count; index++)
        {
            SwitchCase<TValue> item = Cases[index];
            if (!EqualityComparer<TValue>.Default.Equals(item.Value, Value))
                continue;

            // A case change must not retain a child component from the previous branch.
            builder.OpenComponent<Fragment>(0);
            builder.SetKey((index, item.Value));
            builder.AddComponentParameter(1, nameof(Fragment.ChildContent), item.Content);
            builder.CloseComponent();
            return;
        }

        builder.AddContent(2, DefaultContent);
    }
}
