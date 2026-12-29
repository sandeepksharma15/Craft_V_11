namespace Craft.Blazor.CSS;

public sealed class CraftMenu : CraftPopover
{
    protected override string Behavior => "menu";
    protected override bool IsMenu => true;
}
