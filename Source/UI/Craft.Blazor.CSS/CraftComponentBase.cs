using Craft.Utilities.Builders;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Craft.Blazor.CSS;

public abstract class CraftComponentBase : ComponentBase
{
    private ElementReference _element;
    private bool _captureRegistered;

    [Parameter] public string? Id { get; set; }
    [Parameter] public string? Class { get; set; }
    [Parameter] public string? Style { get; set; }
    [Parameter] public bool CaptureElementReference { get; set; }
    [Parameter] public string? PreventDefault { get; set; }
    [Parameter] public string? StopPropagation { get; set; }
    [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Attributes { get; set; }
    public virtual ElementReference Element => CaptureElementReference ? _element : default;

    [Parameter] public EventCallback<MouseEventArgs> OnClick { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnDoubleClick { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnContextMenu { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseEnter { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseLeave { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseOver { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseOut { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseDown { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseUp { get; set; }
    [Parameter] public EventCallback<MouseEventArgs> OnMouseMove { get; set; }
    [Parameter] public EventCallback<WheelEventArgs> OnWheel { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerDown { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerUp { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerEnter { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerLeave { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerMove { get; set; }
    [Parameter] public EventCallback<PointerEventArgs> OnPointerCancel { get; set; }
    [Parameter] public EventCallback<KeyboardEventArgs> OnKeyDown { get; set; }
    [Parameter] public EventCallback<KeyboardEventArgs> OnKeyUp { get; set; }
    [Parameter] public EventCallback<FocusEventArgs> OnFocus { get; set; }
    [Parameter] public EventCallback<FocusEventArgs> OnBlur { get; set; }
    [Parameter] public EventCallback<FocusEventArgs> OnFocusIn { get; set; }
    [Parameter] public EventCallback<FocusEventArgs> OnFocusOut { get; set; }

    protected virtual void ConfigureRootAttributes(Dictionary<string, object> attributes) { }

    protected virtual bool RequiresElementReference => false;
    protected ElementReference RootElement => _element;

    protected RenderFragment RenderRoot(string tag, CssBuilder classes, RenderFragment? content,
        StyleBuilder styles = default) => builder =>
    {
        Dictionary<string, object> root = BuildRootAttributes(classes, styles);
        builder.OpenElement(0, tag);
        builder.AddMultipleAttributes(1, root);

        if (PreventDefault is { } prevent)
            builder.AddEventPreventDefaultAttribute(2, EventName(prevent), true);

        if (StopPropagation is { } stop)
            builder.AddEventStopPropagationAttribute(3, EventName(stop), true);

        _captureRegistered |= CaptureElementReference || RequiresElementReference;

        if (_captureRegistered)
            builder.AddElementReferenceCapture(4, element => _element = element);

        builder.AddContent(5, content);
        builder.CloseElement();
    };

    protected Dictionary<string, object> BuildNativeAttributes(CssBuilder classes)
    {
        Dictionary<string, object> root = BuildRootAttributes(classes, default);
        if (PreventDefault is { } prevent)
            root[$"__internal_preventDefault_{EventName(prevent)}"] = true;

        if (StopPropagation is { } stop)
            root[$"__internal_stopPropagation_{EventName(stop)}"] = true;

        return root;
    }

    private static string EventName(string name)
    {
        if (name.Length < 3 || !name.StartsWith("on", StringComparison.Ordinal)
            || name.Any(c => !char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c)))
            throw new ArgumentException("Use a native event name such as onclick.", nameof(name));

        return name;
    }

    private Dictionary<string, object> BuildRootAttributes(CssBuilder classes, StyleBuilder styles)
    {
        Dictionary<string, object> root = new(StringComparer.OrdinalIgnoreCase);

        if (Attributes is not null)
        {
            foreach ((string key, object value) in Attributes)
                root[key.StartsWith("on", StringComparison.OrdinalIgnoreCase) ? key.ToLowerInvariant() : key] = value;
        }

        classes = classes.AddClassFromAttributes(root).AddClass(Class ?? string.Empty);
        styles = styles.AddStyleFromAttributes(root).AddStyle(Style?.Trim().TrimEnd(';'));
        root.Remove("class");
        root.Remove("style");

        if (classes.NullIfEmpty() is { } className)
            root["class"] = className;

        if (styles.NullIfEmpty() is { } style)
            root["style"] = style;

        if (!string.IsNullOrWhiteSpace(Id))
            root["id"] = Id;

        AddHandler(root, "onclick", OnClick);
        AddHandler(root, "ondblclick", OnDoubleClick);
        AddHandler(root, "oncontextmenu", OnContextMenu);
        AddHandler(root, "onmouseenter", OnMouseEnter);
        AddHandler(root, "onmouseleave", OnMouseLeave);
        AddHandler(root, "onmouseover", OnMouseOver);
        AddHandler(root, "onmouseout", OnMouseOut);
        AddHandler(root, "onmousedown", OnMouseDown);
        AddHandler(root, "onmouseup", OnMouseUp);
        AddHandler(root, "onmousemove", OnMouseMove);
        AddHandler(root, "onwheel", OnWheel);
        AddHandler(root, "onpointerdown", OnPointerDown);
        AddHandler(root, "onpointerup", OnPointerUp);
        AddHandler(root, "onpointerenter", OnPointerEnter);
        AddHandler(root, "onpointerleave", OnPointerLeave);
        AddHandler(root, "onpointermove", OnPointerMove);
        AddHandler(root, "onpointercancel", OnPointerCancel);
        AddHandler(root, "onkeydown", OnKeyDown);
        AddHandler(root, "onkeyup", OnKeyUp);
        AddHandler(root, "onfocus", OnFocus);
        AddHandler(root, "onblur", OnBlur);
        AddHandler(root, "onfocusin", OnFocusIn);
        AddHandler(root, "onfocusout", OnFocusOut);

        ConfigureRootAttributes(root);
        return root;
    }

    private static void AddHandler<T>(Dictionary<string, object> root, string name, EventCallback<T> callback)
    {
        if (callback.HasDelegate)
            root[name] = callback;
    }
}
