# Craft.Permissions.Blazor

Optional, presentation-only Razor components for applications using Craft permissions.
There is no Identity, ASP.NET host, EF, HTTP client or MudBlazor dependency, and no separate
service registration. Native role-only apps can use Blazor's built-in AuthorizeView and
routable [Authorize(Roles = "...")] without this package.

Supply the same catalog definitions and a snapshot for the current authenticated user
and scope. Create a display context once at the page/layout boundary:

```razor
@using Craft.Permissions
@using Craft.Permissions.Blazor

<CascadingValue Value="_display">
    <PermissionView Code="@OrderPermissions.Approve">
        <button type="button" @onclick="ApproveAsync">Approve</button>
    </PermissionView>
</CascadingValue>

@code {
    private PermissionDisplayContext? _display;

    // After obtaining a snapshot from the authenticated API:
    private void SetSnapshot(PermissionCatalog catalog, PermissionSnapshot snapshot)
        => _display = new(catalog, PermissionScope.Tenant, snapshot);
}
```

A missing context/snapshot, wrong scope, mismatched catalog version, malformed bitmap
or unavailable capability does not render ChildContent. Optionally supply a NotAuthorized
fragment, or call context.CanShow(code) directly for presentation such as disabled controls. Use `AnyOf` instead of `Code` to show content when any of
the supplied capabilities is granted. Supplying both or neither fails closed.
Use the same contract for native navigation links:

```razor
<PermissionNavLink Code="@OrderPermissions.Read" href="/orders">Orders</PermissionNavLink>
<PermissionNavLink AnyOf="@AdministrationPermissions" href="/administration">Administration</PermissionNavLink>
```

`PermissionNavLink` forwards attributes and Match to native NavLink and adds no wrapper markup.

The context contains no credentials; there is no implicit load, storage, global state,
authentication provider, claim modification, policy bypass or server authorization cache.
The host owns the authenticated context's lifecycle. Clear it immediately on sign-out,
identity/tenant change, authorization denial, explicit refresh and failed revalidation;
discard a late result from an obsolete load. An unchanged authenticated island may
retain its last verified display during periodic revalidation to avoid losing edits. A scope enum identifies the type, **not** the
specific tenant or user. Never reuse a snapshot across users/tenants. Replace the
context on refresh; do not mark a changing cascading value IsFixed.

Routable pages and every mutation must be independently protected on the server by
native authorization or the appropriate Craft endpoint requirement. Do not use CanShow
as an authorization decision even in server-side components. A disabled or hidden
button does not protect an endpoint.

## Verified host pattern

The in-process Craft.Catalog sample uses static server rendering, native Identity
cookies, request-bound permission and tenant evaluation, and antiforgery-protected
POSTs. See its README. Static SSR can use request services; interactive circuits cannot
reuse the request-bound permission evaluator or an EF request context. The P3.2 reference also demonstrates both Interactive Server and WebAssembly,
with request-bound cookie/antiforgery API transport through optional Craft.Blazor. This library's presentational components do not require a render mode.
