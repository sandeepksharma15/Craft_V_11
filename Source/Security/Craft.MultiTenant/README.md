# Craft.MultiTenant

Optional server-side multi-tenancy integration for .NET 11. Reference this package only in hosts
that use tenancy. Craft.Data remains a provider-neutral save coordinator; the existing
`Craft.Data.TenantFeature<TKey>` and fluent `UseMultiTenancy<TKey>()` retain their namespaces
but now live in this assembly. The package references the ASP.NET shared framework for its HTTP
integration, not a specific database provider, Identity, auditing, or a browser UI.

## Shared database: consumer setup

```csharp
builder.Services.AddCraftHttpTenancy<long>("tenant_id");
builder.Services.AddScoped<ITenantStore<long>, ApplicationTenantDirectory>();
builder.Services.AddScoped<ITenantAccessPolicy<long>, ApplicationTenantMembership>();

builder.Services.AddCraftDbContext<AppDbContext>(
    options => options.UseSqlServer(configuration.GetConnectionString("Application")),
    features => features.UseMultiTenancy<long>().UseSoftDelete());

var app = builder.Build();
app.UseExceptionHandler();
app.UseRouting();
app.UseAuthentication();
app.UseCraftMultiTenant<long>();
app.UseAuthorization();
app.MapControllers();
```

Use `[RequireTenant]` on MVC controllers or `.RequireTenant()` on a minimal API endpoint/group.
The attribute also registers a named authorization requirement for an established context;
omitting the tenant middleware cannot accidentally authorize that endpoint. Do not combine
this metadata with AllowAnonymous. Configure the host's validated authentication scheme before
tenant resolution; select one tenant key/claim type for the HTTP host. Default-key registration
overloads are available (`AddCraftHttpTenancy("tenant_id")`, `UseCraftMultiTenant()`,
`UseMultiTenancy()`). Generic overloads support independent tenant and entity key types.

The resolution sequence is:

1. Require authenticated identity and one tenant candidate claim from authenticated identities.
   Missing/ambiguous/oversized candidates are denied. No automatic header, host, route,
   session or fallback tenant is accepted.
2. Look up the candidate in an authoritative `ITenantStore<TKey>`. The store must be global
   (tenant-independent), not the tenant-filtered application context. Return immutable
   `TenantInfo<TKey>` with stable ID, identifier and active state. Treat deleted, expired or
   suspended tenants as inactive/missing.
3. Invoke `ITenantAccessPolicy<TKey>` for current actor membership. A valid tenant or a signed
   claim alone is not proof of membership. Applications own the membership policy and directory.
4. Establish the scoped context once, before authorization policies, endpoint services,
   repository resolution and auditing. Only authorized and active tenants become available.
   Missing, inactive, unknown and inaccessible tenants all return the same 403 ProblemDetails;
   unauthenticated requests challenge the host scheme. Store/policy exceptions and cancellation
   propagate rather than silently choosing another tenant.

The optional immutable `InMemoryTenantStore<TKey>` suits tests and static registries: it rejects
duplicate IDs/identifiers and does exact case-sensitive lookup. For real mutable membership and
tenant directories implement the read contract against a trusted global store, or opt into [Craft.IdentityEF.Security](../../Data/Craft.IdentityEF.Security/README.md) for persisted global accounts, directory and membership. There is no
automatic cache or distributed invalidation claim. If the application needs route/header
selection instead of a claim, register a custom `ITenantIdentifierSource` before
AddCraftHttpTenancy; its output is still only an untrusted candidate, and the same membership
check is mandatory.

## Non-HTTP jobs and design-time access

```csharp
services.AddCraftMultiTenant<long>();

// Trusted worker execution: create a new scope per authorized tenant operation.
await using var scope = serviceProvider.CreateAsyncScope();
var initializer = scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>();
initializer.Establish(authorizedTenant);
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

Resolve active state and authorize the worker's tenant from trusted persisted job metadata before
calling Establish. The initializer is host infrastructure, never a consumer-facing switch-tenant
API. The existing `ICurrentTenant<TKey>` is read-only; before establishment it reports no
identity. There is no AsyncLocal/global mutable tenant or default tenant; a second establishment
requires a new DI scope. Contexts/options must be resolved only after establishment, are scoped,
and must not be pooled. Design-time model generation supports a missing active tenant; query
and write access to scoped entities does not.

A host that already implements a trusted current tenant can continue registering its own
`ICurrentTenant<TKey>` and using `UseMultiTenancy<TKey>()` without the Craft scope registration.
Do not mix or replace the built-in reader/initializer with a separate service.

## Tenant-owned persistence

Implement `IHasTenant<TKey>` on tenant-owned entities. The context snapshots the established
tenant; named `Craft.Tenant` query filters compose independently with soft deletion.
Inserts receive tenant ownership (including key generation before tracking), updates and deletes
validate current/original ownership, and concurrency predicates include TenantId. Global
entities remain global, intentionally. Relationships to tenant principals must have tenant-owned
dependents with matching tenant columns in both FK and principal key. Owned relationships inherit
the owner's scope; many-to-many links and inherited relationships must not bypass tenant ownership.
Use explicit join entities rather than a global implicit join. Tenant-ID types must match.
Use numeric/Guid IDs where possible. If using string IDs, configure provider-specific collation
and uniqueness so database equality matches the directory's canonical key equality; do not create
IDs differing only by provider-insensitive case/accent/trailing spaces. The framework cannot
guarantee string isolation across arbitrary database collations.

Filters and tracked write guards are not a replacement for database authorization/RLS. Raw SQL,
bulk commands, unrestricted IgnoreQueryFilters, and already-tracked EF Find can bypass safeguards.
Do not expose these operations on untrusted paths; administrative access uses an explicitly
authorized context. Tenant-specific uniqueness and migration backfills remain application-owned.

## Separate tenant databases (optional)

```csharp
services.AddCraftTenantDbContext<AppDbContext, long>(
    (provider, tenantId, options) =>
    {
        // Resolve the trusted connection/provider from your secret/configuration service.
        var connection = provider.GetRequiredService<ApplicationDatabaseDirectory>().GetConnection(tenantId);
        options.UseSqlServer(connection);
    },
    features => features.UseSoftDelete().UseConcurrency());
```

This registration performs provider configuration only after an established non-default tenant
is available; it also adds the tenant persistence feature. Do not call UseMultiTenancy again in
the features callback. The connection delegate is synchronous (EF options construction);
load asynchronous secret/database routing metadata before resolving the context.
Unknown mappings or invalid configuration must fail without fallback; never derive a connection
string from request headers/claims. Connection strings are not stored in TenantInfo or exposed
to clients. Same context/model schema for all tenant databases; migration deployment, provisioning,
provider compatibility and RLS are host-owned. Use a dedicated design-time factory. Tested with
two independent SQLite databases; production-provider routing requires deployment validation.

## Auditing

Use the same read-only scoped tenant when implementing IAuditContext from Craft.Auditing.
Format its stable key invariantly into AuditIdentity.TenantId; establish scope before
persistence. The [catalog sample](../../../Samples/Craft.Catalog/README.md) demonstrates this
adapter and two distinct users/tenants, including rollback, cross-tenant QuerySpec/write
denials and soft-delete isolation. AuditTrail remains a privileged global table; tenant-facing
audit reads must explicitly filter/authorize by tenant. Auditing is not required by this package.
