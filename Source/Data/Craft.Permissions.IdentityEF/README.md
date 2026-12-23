# Craft.Permissions.IdentityEF

Optional global relational security storage on an existing CraftSecurityDbContext (not a
tenant-routed business context). No specific database provider, UI or distributed cache.
For the default key types:

```csharp
// Existing security registration: append to its existing options callback.
options.UseSqlServer(connectionString).UseCraftPermissionStorage();

// In the host's services registration, after AddCraftIdentitySecurity:
services.AddCraftPermissions<MySecurityContext>(catalog);

// In trusted deployment tooling, after applying the application's EF migration:
var plan = await provisioner.PlanAsync(token);
// Display/review permission and application-role changes before applying.
var result = await provisioner.ApplyAsync(plan, token);
// Initial trusted administrator onboarding, not an HTTP endpoint:
await provisioner.AssignTenantRoleAsync(userId, tenantId, "orders.admin", token);
```

Use the same storage option in the design-time context factory. For built-in generic
`CraftUser<TKey>` and `CraftRole<TKey>` with explicit user/tenant keys, use:

```csharp
options.UseSqlServer(connectionString).UseCraftPermissionStorage<long, long>();
services.AddCraftPermissions<MySecurityContext, long, long>(catalog);
```

The full typed overloads remain available for custom user and role types (supported keys:
int, long, Guid or string). Default scope is Tenant;
non-tenant apps can opt into Application. Platform is distinct from both. App roles require
explicit provisioning per scope; tenant grants require an active membership. Trusted global
and tenant assign/revoke are available to deployment and onboarding tooling. Never expose
IPermissionProvisioner directly to remote callers.

## Tables and invariants

- CraftPermissionDefinitions and CraftRoles hold synchronized definitions, custom roles and retired
  code tombstones. CraftRolePermissions stores normalized grants.
- CraftTenantRoleAssignments has a composite membership foreign key and membership epoch;
  CraftGlobalRoleAssignments has an explicit Application or Platform scope.
- CraftAuthorizationState is a versioned write fence; CraftAuthorizationRevisions tracks
  per-scope changes. CraftAuthorizationAudit contains append-only mutation details, typed hashed
  actor/target keys and timestamp. Restrict DB write access to the authorized services.
- Apply a reviewed plan with the expected version and revision. Retired codes cannot be reused.
  Application roles are authoritative in code, runtime immutable; tenant custom roles are not
  overwritten by deployment, but retired or scope-incompatible grants are removed.
- Delegated management and assignment are different nondelegable capabilities. Administrators
  cannot delegate capabilities they do not possess, grant nondelegable permissions or roles,
  assign/revoke themselves, change application roles or cross tenant boundaries.
- Authorization writes run with serializable transactions, rechecking the actor and scope
  after taking the write fence. Audit and revision updates commit together. Catalog mismatch,
  missing membership or inactive account deny access. DB failures fail closed; hosts should
  treat transient transaction conflicts as retry/reload conditions.
- Tracked membership changes to IsActive or expiry rotate its authorization epoch, including
  expiry extensions, preventing old assignments from reappearing on rejoin. Deletion cascades
  assignment cleanup. Use normal tracked membership writes through the configured security
  context; direct SQL/ExecuteUpdate and other bypasses must rotate the epoch themselves.
- No cross-request authorization cache, automatic catalog deployment, role inheritance, direct
  grants or deny overrides. Reads resolve fresh DB state; profile before introducing caching.
  Business transactions requiring stricter concurrent revocation semantics must arrange their
  own transactional coordination.

Before production: review migrations and plans, establish privileged onboarding/recovery,
audit access/retention, monitor DB contention, and use application-specific resource rules.
