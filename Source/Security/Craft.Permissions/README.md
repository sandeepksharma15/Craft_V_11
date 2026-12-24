# Craft.Permissions

Opt-in code-defined authorization. Applications that only need native Identity roles can
continue using [Authorize(Roles = "...")] without referencing any permission package.
Applications using Craft's scoped roles use RequireCraftRole or RequirePermission instead;
the two role systems are deliberately not implicitly combined.

## Declare access

Reference Craft.Permissions and optionally add Craft.Permissions.Generators as a
private [analyzer package](../Craft.Permissions.Generators/README.md) at the same
version, or as an analyzer project reference (OutputItemType="Analyzer"
ReferenceOutputAssembly="false") when building from source. It is not a runtime dependency.

```csharp
[PermissionResource("orders", "Read", "Create", "Update", "Delete", "Approve", Group = "Orders")]
public static partial class OrderPermissions;

PermissionCatalog catalog = new(Craft.Generated.GeneratedPermissionCatalog.Definitions,
[
    new("orders.reader", "Order reader", PermissionScope.Tenant, [OrderPermissions.Read], Delegable: true),
    new("orders.admin", "Order administrator", PermissionScope.Tenant,
        [PermissionCatalog.ManageRoles, PermissionCatalog.AssignRoles, OrderPermissions.Read,
         OrderPermissions.Create, OrderPermissions.Update, OrderPermissions.Delete, OrderPermissions.Approve])
]);
```

No generator is required: supply PermissionDefinition records directly. Codes are stable
lowercase identifiers, not database sequence numbers. Arbitrary capabilities including approval
are supported. Roles are code-defined templates at an explicit Application, Tenant or Platform
scope. Application roles do not inherit; tenant custom roles have a reserved tenant. prefix
and clone a template's permissions once, not dynamically. Grants are additive; no direct user
grants, denies or hierarchy.

## Consumer and UI

Use the EF adapter only when durable authorization is needed and the ASP.NET adapter for native
endpoint authorization. The evaluator resolves from trusted request identity and scope,
never an incoming permission list. A missing tenant is not a platform/application fallback.

```csharp
bool allowed = await evaluator.CanAsync(OrderPermissions.Approve, cancellationToken: token);
```

PermissionCatalog.Snapshot encodes one scope's effective capability bits using deterministic
ordinal ordering of canonical codes, with Base64url encoding, catalog wire version and opaque
revision. JSON keys are v, s, r, p. The bitmap is ceil(N / 8) bytes before Base64url; 1,000
application capabilities plus two built-ins require 126 raw bytes (168 encoded characters),
plus metadata. The client needs the same permission definitions but not role assignments or
role templates. HasPermission fails closed for mismatched versions, scopes or invalid encodings.
UI must clear snapshots on logout, identity/scope change or denial and refresh when appropriate.
A received bitmap never authorizes the server; do not add it to JWTs or trust it on requests.

Permission checks gate capabilities; ownership, workflow state, row-level visibility and resource
policies are application rules. Apply visibility predicates before projection, paging, counts or
existence checks; enforce individual and bulk mutations. See the Catalog sample,
[EF storage](../../Data/Craft.Permissions.IdentityEF/README.md) and
[ASP.NET integration](../../Web/Craft.Permissions.AspNetCore/README.md).
