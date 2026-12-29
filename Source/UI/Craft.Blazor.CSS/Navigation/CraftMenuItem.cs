using Craft.Utilities.Builders;

namespace Craft.Blazor.CSS;

public sealed class CraftMenuItem : CraftButton
{
    protected override CssBuilder ButtonClasses => default;

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        base.ConfigureRootAttributes(attributes);
        attributes["type"] = "button";
        attributes["role"] = "menuitem";
        attributes["tabindex"] = "-1";
    }
}
