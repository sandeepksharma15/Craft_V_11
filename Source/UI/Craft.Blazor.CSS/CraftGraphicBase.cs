using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public abstract class CraftGraphicBase : CraftComponentBase
{
    [Parameter] public string? Label { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        if (!string.IsNullOrWhiteSpace(Label))
            attributes["aria-label"] = Label;

        if (attributes.ContainsKey("aria-label") || attributes.ContainsKey("aria-labelledby"))
        {
            attributes.Remove("aria-hidden");
            attributes["role"] = "img";
        }
        else
            attributes["aria-hidden"] = "true";
    }
}
