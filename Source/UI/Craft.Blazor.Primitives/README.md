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
Interactive reference lifecycle and typed event/form conventions have their
own validation milestone. Native HTML inputs, bindings and framework form
components remain usable unchanged.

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

## Declarative flow (P3.3.3 – planned, not shipped)

- `If` and `Unless` conditionally render fragments; hidden branches are not
  rendered. `Fragment` adds no element.
- `ForEach<T>` supports a typed item template and optional empty fragment.
  Keep item identity explicit using native `@key`.
- `For` renders a finite integer range with inclusive start, exclusive end
  and nonzero step (default 1); ascending and descending ranges, empty
  ranges and overflow handling must be explicit and tested.
- `Switch<T>` compares typed values, selects at most one branch (first
  matching case in declared order), and optionally renders a default.
  Use explicit ordered cases and a single render decision rather than
  mutable child registration or a multi-render discovery phase.
  Decide the final concise Razor API with consumer markup tests.

These optional constructs supplement native Razor control flow. They must
not wrap output in hidden DOM containers or replace framework constructs
such as AuthorizeView, EditForm, Virtualize or native directives.
