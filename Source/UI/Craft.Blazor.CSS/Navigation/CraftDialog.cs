namespace Craft.Blazor.CSS;

public class CraftDialog : CraftPopover
{
    protected override string Behavior => "dialog";
    protected override bool Modal => true;
    protected override string PanelClass => "craft-dialog";
}
