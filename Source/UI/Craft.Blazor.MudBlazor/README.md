# Craft.Blazor.MudBlazor

Optional MudBlazor 9.16 adapter for .NET 11. Neither primitives nor the neutral
components require this package. Register MudBlazor once in each interactive
host (Server and WebAssembly as applicable):

```csharp
using MudBlazor.Services;
builder.Services.AddMudServices();
```

Include MudBlazor's CSS and JS in the application's host page:

```html
<link href="_content/MudBlazor/MudBlazor.min.css" rel="stylesheet" />
<script src="_content/MudBlazor/MudBlazor.min.js"></script>
```

Use `@using Craft.Blazor.MudBlazor` and the existing typed HTTP services.
No provider registration is required for the table/cards beyond MudBlazor's
normal host configuration. Use MudThemeProvider in the interactive layout for the standard theme.

```razor
<MudQueryTable T="ProductDto" Service="@Products" Query="@Query">
    <HeaderContent><th scope="col">Name</th></HeaderContent>
    <RowTemplate Context="product"><td>@product.Name</td></RowTemplate>
</MudQueryTable>
<MudQueryCards T="ProductDto" Service="@Products" Query="@Query">
    <ItemTemplate Context="product"><h3>@product.Name</h3></ItemTemplate>
</MudQueryCards>
```

Build filters and sort requests with the existing QueryBuilder; replace
Query with a new request (page 1 for a changed filter). Paging uses the
returned PageInfo, not a second local paging system. A new service or query
clears old results and cancels the outstanding load; late results cannot
replace the current view. ItemKey is optional for stable row/card identity.
ReloadAsync is available after mutations. Use native MudBlazor controls or
Razor for more specialized layouts; arbitrary auto-generated search forms
and grid-column metadata are deliberately not imposed.

```razor
<MudEditor TModel="ProductInput" TResponse="ProductDto"
           Model="@Model" Submit="CreateAsync" Saved="CreatedAsync">
    <Fields Context="input">
        <label for="name">Name</label>
        <InputText id="name" @bind-Value="input.Name" />
    </Fields>
</MudEditor>
```

The editor uses native EditForm, DataAnnotationsValidator and ValidationSummary.
Submit is a typed HttpResult callback; the caller owns model mapping, business
validation and navigation. Failed optionally delivers the typed failure for application-owned messages. Conflicts or uncertain write outcomes block another
submission until the caller intentionally supplies a reloaded model. No
automatic retries or server error text rendering.

For versioned writes, initialize CrudOperations with the typed CRUD service.
LoadAsync captures the original response ETag, UpdateAsync sends it and returns
the newly versioned response, DeleteAsync sends the same original version, and
CreateAsync delegates directly. By default a missing/weak/wildcard ETag prevents
a write locally. Explicitly opt out only for an intentionally unversioned
API. HTTP 409/412 are preserved, never bypassed or silently retried. Applications
remain responsible for authorization, confirmation, and conflict resolution.

The published Catalog demonstrates both modes with isolated in-memory HTTP
fixture data (no real catalog mutations). P3.4 will integrate app-specific
authorized production screens; this adapter does not authorize anything.
