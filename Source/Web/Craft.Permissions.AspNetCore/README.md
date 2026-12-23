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

For generic controllers apply permission metadata to read, query/count/any, write and batch
operations. The Catalog uses class-level Read and explicit action attributes on mutations
(Create, Update, Delete, Restore); read is deliberately required for all its operations.
Other apps can choose independent read/write policies. Keep row-level filtering and
resource-specific checks in the domain/repository and controller, not in the bitmap.
