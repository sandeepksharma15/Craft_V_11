# Craft.Blazor.Primitives

Optional semantic elements for Blazor, independent of Craft.Blazor browser transport,
permissions, persistence, hosting and UI libraries. No service registration, JavaScript,
CSS, component providers or consumer-side code generation.

Add a project/package reference and import the namespace once in `_Imports.razor`:

```razor
@using Craft.Blazor.Primitives
```

The semantic catalogue includes native app-content container and void elements:

```razor
<Section class="catalog" aria-label="Products">
    <H1>Products</H1>
    <P>Manage your catalogue.</P>
    <Div>
        <Span>Available</Span>
        <Img src="/images/product.svg" alt="Product" />
    </Div>
    <Hr />
    <a href="/catalog">Native HTML is always welcome</a>
</Section>
```

The catalogue covers document sections, text, lists, tables, native forms,
media, disclosure and other app-content elements; see `Elements/elements.json`
for the full list. Document-level elements (including head metadata), executable
script/style, template/slot, obsolete elements and SVG/MathML remain native
markup. Raw-text and specialized elements such as textarea/iframe should not
contain interactive child components; use native APIs for those specialized
behaviors.
Each renders one corresponding HTML element; no extra element, class, role,
inline style, default ID or hidden state. Use standard HTML attribute names
(`class`, `id`, `style`, `aria-*`, `data-*`, etc.).
Pass attributes normally or use `AdditionalAttributes` for a dictionary; follow
native Blazor attribute splatting rules rather than mixing an explicitly
supplied dictionary with otherwise unmatched parameters on the same element.
Container elements accept normal Razor `ChildContent`; void elements do not.
Text remains encoded by the native renderer; do not pass untrusted markup or
event-handler strings as attributes.

The common base `HtmlElement` provides attributes and opt-in DOM reference
capture. A component `@ref` is not an HTML `ElementReference`. When a native
DOM reference is needed, use `CaptureElementReference="true"` before first
render and read the component's `Element` after interactive rendering; no
reference is captured by default. This API is not usable during static SSR.
The primitives forward native Razor event directives (such as `@onclick`,
`@oninput`) through attribute splatting. Razor HTML event modifiers cannot be combined with the corresponding directive on a component (RZ10010); use explicit `PreventDefault="onclick"` or `StopPropagation="onclick"` parameters, or ordinary native markup when several distinct event modifiers are needed. Use native
`EditForm` and its InputBase-derived controls for typed binding/validation;
a semantic `Input` is deliberately not an InputBase implementation.
Native component directives are not all equivalent to HTML directives: for
static SSR named forms use native HTML forms or EditForm, not a semantic Form
wrapper with a component-level `@formname`.

## Maintainer workflow

`Elements/elements.json` is the explicit catalogue; it distinguishes elements
with children from HTML void elements. From the repository root run:

```sh
python3 .github/scripts/generate-blazor-primitives.py
python3 .github/scripts/generate-blazor-primitives.py --check
```

The deterministic output `Generated/SemanticElements.g.cs` is checked in
and verified in CI, so ordinary .NET builds and consuming applications
require neither Python nor an analyzer. New entries must preserve the native
tag name and void/container contract. Larger features (typed input controls,
navigation, styling, layout and business behavior) do not belong in this
generator.

The test project renders components with the native Blazor HTML renderer,
including a consumer Razor fixture. The published Catalog demonstrates
generated primitives in both interactive render modes. Component instances
have a rendering cost; native markup is always valid, especially for
large repeated tables.

## Declarative flow

- `If` and `Unless` conditionally render fragments; hidden branches are not
  rendered. `Fragment` adds no element.
- `ForEach<T>` supports a typed item template and optional empty fragment.
  Keep item identity explicit using native `@key`.
- `For` renders a finite integer range with inclusive start, exclusive end
  and nonzero step (default 1); ascending/descending ranges and empty
  ranges follow the direction of the step. Integer overflow is avoided by widening the loop counter.
- `Switch<T>` compares typed values, selects at most one branch (first
  matching case in declared order), and optionally renders a default.
  Use explicit ordered cases and a single render decision rather than
  mutable child registration or a multi-render discovery phase.
  The typed case values use the default equality comparer; no fall-through.

These optional constructs supplement native Razor control flow. They must
not wrap output in hidden DOM containers or replace framework constructs
such as AuthorizeView, EditForm, Virtualize or native directives.

```razor
<If Condition="@IsLoading">
    <Then><P>Loading...</P></Then>
    <Else><P>Ready</P></Else>
</If>
<For EndExclusive="5" Context="index">
    <P>Item @index</P>
</For>
<ForEach Items="@Products" Context="product">
    <ItemTemplate><P @key="product.Id">@product.Name</P></ItemTemplate>
    <EmptyContent><P>No products</P></EmptyContent>
</ForEach>
<Switch Value="@Status" Cases="@StatusCases">
    <DefaultContent><P>Unknown</P></DefaultContent>
</Switch>

@code {
    private IReadOnlyList<SwitchCase<string>> StatusCases =>
    [
        new("ready", @<P>Ready</P>),
        new("busy", @<P>Busy</P>)
    ];
}
```

`If` also supports direct ChildContent when no named Then is needed.
`Unless` and `Fragment` take direct child content. ForEach enumerates once and
accepts null as empty. Use ordinary typed case data for Switch instead of
a hidden registration phase; only the selected fragment executes. Use native
control flow rather than generating very large component trees; range sizes and
collection limits belong to the caller.

## Native events and forms

```razor
<Label for="name">Name</Label>
<Input id="name" value="@Name" @oninput="NameChanged" />
<Button type="button" @onclick="SaveAsync">Save</Button>

<EditForm Model="@Model" OnValidSubmit="SaveAsync">
    <DataAnnotationsValidator />
    <Craft.Blazor.Primitives.Label for="product">Product</Craft.Blazor.Primitives.Label>
    <InputText id="product" @bind-Value="Model.Name" />
    <ValidationMessage For="@(() => Model.Name)" />
    <Button type="submit">Save</Button>
</EditForm>
```

For a native input event use ChangeEventArgs; use InputText/InputNumber/
InputCheckbox/InputSelect and `@bind-Value` for typed EditContext integration.
No separate OnClick alias, inferred input type or automatic form submission. When the native Forms namespace is imported, qualify Craft.Blazor.Primitives.Label to distinguish it from the framework generic Label component.
Preserve native label association, element roles and boolean attributes. The
host remains responsible for accessible labels, keyboard behavior, validation
and independently authorizing operations.

## Rendering and verification

The xUnit v3 tests compare every generated component's native tag and
attributes and exercise ordinary consumer markup, range limits, one-pass
enumeration, typed branches, native event modifier output and a 500-row
native/primitive table equivalence test. The table test logs both measured
render times rather than enforcing a timing threshold on shared CI runners.
It is not a general performance guarantee.

The published Catalog browser smoke test exercises both actual interactive
render modes, not simulated modes: event callbacks and modifiers, element
focus, native EditForm validation, range rendering, branch changes and
preservation of keyed input state when a collection is reordered.
