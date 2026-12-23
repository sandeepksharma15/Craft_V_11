using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Craft.Blazor.Primitives;

/// <summary>Renders one semantic HTML element with native attributes.</summary>
public abstract class HtmlElement : ComponentBase
{
    #region Properties

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

    /// <summary>Native event name, for example onclick, whose default action should be prevented.</summary>
    [Parameter]
    public string? PreventDefault { get; set; }

    /// <summary>Native event name whose propagation within Blazor should stop.</summary>
    [Parameter]
    public string? StopPropagation { get; set; }

    /// <summary>Opt in before the first render when an interactive DOM reference is needed.</summary>
    [Parameter]
    public bool CaptureElementReference { get; set; }

    /// <summary>The DOM reference is available after interactive rendering when capture is enabled.</summary>
    public ElementReference Element { get; private set; }

    protected abstract string TagName { get; }

    protected virtual RenderFragment? Content => null;

    #endregion

    #region Methods

    protected override void OnParametersSet()
    {
        ValidateEventName(PreventDefault, nameof(PreventDefault));
        ValidateEventName(StopPropagation, nameof(StopPropagation));

        if (!CaptureElementReference)
            Element = default;
    }

    protected sealed override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, TagName);
        builder.AddMultipleAttributes(1, AdditionalAttributes);

        if (PreventDefault is { } prevent)
            builder.AddEventPreventDefaultAttribute(2, prevent, true);

        if (StopPropagation is { } stop)
            builder.AddEventStopPropagationAttribute(3, stop, true);

        if (CaptureElementReference)
            builder.AddElementReferenceCapture(4, reference => Element = reference);

        if (Content is { } content)
            builder.AddContent(5, content);

        builder.CloseElement();
    }

    private static void ValidateEventName(string? name, string parameter)
    {
        if (name is not null && (name.Length < 3 || !name.StartsWith("on", StringComparison.Ordinal)
            || name.Any(character => !char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character))))
            throw new ArgumentException("Use a native event name such as onclick.", parameter);
    }

    #endregion
}
