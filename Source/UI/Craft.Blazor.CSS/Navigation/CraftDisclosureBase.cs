using Microsoft.AspNetCore.Components;

namespace Craft.Blazor.CSS;

public abstract class CraftDisclosureBase : CraftNavigationBase
{
    private bool _expanded;

    [Parameter] public bool Open { get; set; }
    [Parameter] public EventCallback<bool> OpenChanged { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    protected override bool? RequestedOpen => _expanded;

    public override Task SetParametersAsync(ParameterView parameters)
    {
        if (parameters.TryGetValue(nameof(Open), out bool open))
            _expanded = open;

        return base.SetParametersAsync(parameters);
    }

    protected override Task OnOpenChangedAsync(bool open)
    {
        _expanded = open;
        return OpenChanged.InvokeAsync(open);
    }
}
