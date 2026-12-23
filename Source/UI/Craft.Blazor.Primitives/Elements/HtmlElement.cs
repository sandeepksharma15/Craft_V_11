using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Craft.Blazor.Primitives;

/// <summary>Renders one semantic HTML element with native attributes.</summary>
public abstract class HtmlElement : ComponentBase
{
    #region Properties

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? AdditionalAttributes { get; set; }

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
        if (!CaptureElementReference)
            Element = default;
    }

    protected sealed override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, TagName);
        builder.AddMultipleAttributes(1, AdditionalAttributes);

        if (CaptureElementReference)
            builder.AddElementReferenceCapture(2, reference => Element = reference);

        if (Content is { } content)
            builder.AddContent(3, content);

        builder.CloseElement();
    }

    #endregion
}
