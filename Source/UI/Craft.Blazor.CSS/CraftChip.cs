using Craft.Utilities.Builders;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Craft.Blazor.CSS;

public sealed class CraftChip : CraftButton
{
    [Parameter] public bool Pressed { get; set; }
    [Parameter] public EventCallback<bool> PressedChanged { get; set; }
    protected override CssBuilder ButtonClasses => CssBuilder.Default("craft-chip");

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        base.ConfigureRootAttributes(attributes);
        attributes["type"] = "button";
        attributes["aria-pressed"] = Pressed ? "true" : "false";

        if (!PressedChanged.HasDelegate || attributes.TryGetValue("disabled", out object? value) && value is not null and not false)
            return;

        attributes.TryGetValue("onclick", out object? observer);
        attributes["onclick"] = EventCallback.Factory.Create<MouseEventArgs>(this, async args =>
        {
            await PressedChanged.InvokeAsync(!Pressed);
            if (observer is EventCallback<MouseEventArgs> typed)
                await typed.InvokeAsync(args);
            else if (observer is EventCallback callback)
                await callback.InvokeAsync(args);
            else if (observer is MulticastDelegate handler)
                await new EventCallback(null, handler).InvokeAsync(args);
        });
    }
}
