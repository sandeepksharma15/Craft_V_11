namespace Craft.Blazor.CSS;

public sealed class CraftSwitch : CraftCheckbox
{
    protected override string InputClass => "craft-switch";

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        base.ConfigureRootAttributes(attributes);
        attributes["role"] = "switch";
    }
}
