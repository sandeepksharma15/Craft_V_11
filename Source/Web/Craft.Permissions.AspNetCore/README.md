# Craft.Permissions.AspNetCore

Optional native ASP.NET Core handler and explicitly mapped administration endpoints.
After registering the evaluator:

```csharp
services.AddCraftPermissionAuthorization();

// Role-based page or coarse access:
[RequireTenant]
[RequireCraftRole("orders.reader")]
public sealed class OrdersPageController : ControllerBase;

// Granular access on a tenant action:
[RequirePermission(OrderPermissions.Approve)]
public IActionResult Approve() => NoContent();

// Minimal API:
app.MapPost("/orders/{id}/approve", ApproveOrder)
    .RequireTenant().RequirePermission(OrderPermissions.Approve);

// Optional self snapshot and delegated administration:
app.MapCraftPermissionEndpoints<long>("/security/permissions").RequireTenant();
```

For tenant apps, configure trusted current-user/tenant services and run UseCraftMultiTenant
after authentication, before authorization. RequireTenant (or matching trusted tenant
resolver) must be present for each tenant route. The handler evaluates the current authenticated
HTTP principal only; do not use it for a different principal or offline authorization. Global
routes should use explicit Application or Platform permissions and host session policies.
Combine native contextual/resource policies when a capability alone is insufficient.
Keep ordinary Identity-only apps on native role policies without installing this package.

The optional group exposes GET /snapshot (no-store), GET /roles, POST /roles,
POST /roles/clone, PUT/DELETE /roles/{roleId}, GET /users/{userId}/roles,
PUT/DELETE /users/{userId}/roles/{roleId}. The trusted provisioning interface is not exposed.
Admin operations are independently authorized by the server, even when called outside HTTP.
Map with your existing authentication, HTTPS, exception, request-size and rate-limit policies.
For cookie-authenticated hosts add the host's antiforgery protections before mapping writes;
the Catalog uses bearer authentication or its isolated test authentication scheme.

## Generic CRUD controllers

Reference the optional permission adapter and apply one controller attribute; no action overrides
are needed just to attach permission metadata:

```csharp
[RequireTenant]
[RequireCrudPermissions(OrderPermissions.Read, OrderPermissions.Create,
    OrderPermissions.Update, OrderPermissions.Delete)]
public sealed class OrdersController(IRepository<Order> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : SoftDeleteEntityController<Order, OrderDto, CreateOrder, UpdateOrder>(repository, options, mapper)
{
    protected override void ApplyUpdate(UpdateOrder model, Order entity)
        => Mapper.Map(model, entity);
}
```

The Craft base actions carry provider-neutral CRUD metadata. Read covers item, deleted-item,
page, existence, count, any, and all query actions (including POST searches). Create, Update,
and Delete cover single and batch actions. Restore uses Update by default; set the attribute's
`Restore` property for a separate capability. By default each operation requires only its own
permission. Set `RequireReadForWrites = true` if every inherited mutation also requires Read,
as Catalog does. For read-only bases, `[RequireCrudPermissions(OrderPermissions.Read)]` is enough.

The convention adds native authorization metadata for endpoint-routed MVC (`MapControllers`).
An inherited action without a valid configured permission, an unclassified action without its
own `[RequirePermission]` or `[RequireCraftRole]`, or an `[AllowAnonymous]` attribute on a protected
controller/action fails MVC action discovery. Overriding an inherited action preserves its
operation classification; add further requirements rather than reclassifying it. Use separate controllers for anonymous routes;
do not apply endpoint conventions which bypass authorization. Custom capability actions,
such as Approve, still declare their own explicit policies and scope. Any other native
authorization or resource restrictions remain additive.

Multiple requirements for the same declared scope are checked against one authoritative access
read in a single native authorization evaluation, not a shared or cross-request cache.
Keep row-level filtering and resource-specific checks in the domain/repository and controller.
