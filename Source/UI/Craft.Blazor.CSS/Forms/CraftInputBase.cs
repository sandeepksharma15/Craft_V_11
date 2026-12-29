using System.Linq.Expressions;
using Craft.Utilities.Builders;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Craft.Blazor.CSS;

public abstract class CraftInputBase<TValue> : CraftComponentBase, IDisposable
{
    #region Fields

    private readonly string _generatedId = $"craft-{Guid.NewGuid():N}";
    private EditContext? _context;

    #endregion

    #region Properties

    [CascadingParameter] protected EditContext? Context { get; set; }
    [Parameter] public TValue? Value { get; set; }
    [Parameter] public EventCallback<TValue> ValueChanged { get; set; }
    [Parameter] public Expression<Func<TValue>>? ValueExpression { get; set; }
    [Parameter, EditorRequired] public string Label { get; set; } = string.Empty;
    [Parameter] public string? HelpText { get; set; }
    [Parameter] public string? FieldClass { get; set; }
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public bool Required { get; set; }
    [Parameter] public bool ReadOnly { get; set; }

    protected string ControlId => string.IsNullOrWhiteSpace(Id) ? _generatedId : Id;
    protected FieldIdentifier Field { get; private set; }
    protected IEnumerable<string>? Errors => Context?.GetValidationMessages(Field);
    protected Expression<Func<TValue>> Binding => ValueExpression ?? (() => Value!);
    protected virtual bool SupportsReadOnly => false;
    protected virtual bool Check => false;
    protected virtual string InputClass => "craft-input";
    protected bool Locked => Disabled || ReadOnly;
    protected EventCallback<TValue> Change => Locked ? default : ValueChanged;

    #endregion

    #region Methods

    protected override void OnParametersSet()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Label);

        if (Context is not null && ValueExpression is null)
            throw new InvalidOperationException("Use @bind-Value or supply ValueExpression inside an EditForm.");

        Field = FieldIdentifier.Create(Binding);
        if (Context == _context)
            return;

        Unsubscribe();
        _context = Context;
        if (_context is not null)
            _context.OnValidationStateChanged += ValidationChanged;
    }

    protected RenderFragment RenderField(RenderFragment control) => builder =>
    {
        builder.OpenComponent<CraftField>(0);
        builder.AddComponentParameter(1, nameof(CraftField.For), ControlId);
        builder.AddComponentParameter(2, nameof(CraftField.Label), Label);
        builder.AddComponentParameter(3, nameof(CraftField.HelpText), HelpText);
        builder.AddComponentParameter(4, nameof(CraftField.Errors), Errors);
        builder.AddComponentParameter(5, nameof(CraftField.Check), Check);
        builder.AddComponentParameter(6, nameof(CraftField.Class), FieldClass);
        builder.AddComponentParameter(7, nameof(CraftField.ChildContent), control);
        builder.CloseComponent();
    };

    protected Dictionary<string, object> InputAttributes()
        => BuildNativeAttributes(CssBuilder.Default(InputClass));

    protected override void ConfigureRootAttributes(Dictionary<string, object> attributes)
    {
        attributes["id"] = ControlId;
        if (Disabled || (ReadOnly && !SupportsReadOnly))
            attributes["disabled"] = true;

        if (ReadOnly && SupportsReadOnly)
            attributes["readonly"] = true;

        if (Required)
            attributes["required"] = true;

        List<string> descriptions = [];
        if (attributes.TryGetValue("aria-describedby", out object? existing) && existing is string ids)
            descriptions.AddRange(ids.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (!string.IsNullOrWhiteSpace(HelpText))
            descriptions.Add($"{ControlId}-help");

        if (Errors?.Any() == true)
        {
            attributes["aria-invalid"] = "true";
            descriptions.Add($"{ControlId}-errors");
        }

        if (descriptions.Count > 0)
            attributes["aria-describedby"] = string.Join(' ', descriptions.Distinct());
    }

    private void ValidationChanged(object? sender, ValidationStateChangedEventArgs args)
        => _ = InvokeAsync(StateHasChanged);

    private void Unsubscribe()
    {
        if (_context is not null)
            _context.OnValidationStateChanged -= ValidationChanged;
    }

    public void Dispose()
    {
        Unsubscribe();
        GC.SuppressFinalize(this);
    }

    #endregion
}
