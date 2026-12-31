# Consumer simplicity audit

**Milestone 25 update.** [Package consumption](NuGet-Packaging.md), [five starters](../Templates/README.md) and [source generation](../Tools/Craft.Cli/README.md) are now tested in CI. The opportunities below describe the earlier baseline.

## Objective

Test an ordinary consumer's path, not the framework's largest reference host.
The independent [Craft.Quickstart](../Samples/Craft.Quickstart/README.md) starts
with a model/DTO, normal provider, one context, one controller, a typed client,
and a native role-only static SSR page. Its executable and tests exercise the
actual HTTP, EF, semantic Razor and permission-independent path. Catalog
remains the comprehensive interactive, multi-tenant and infrastructure reference.

## Findings and changes

Counts are based on the actual public call sites and signatures before/after
the audit, not an estimate of programming time or total lines of an application.

| Consumer task | Before | After |
| --- | --- | --- |
| Register feature-free Craft context | Provider callback plus mandatory empty feature callback | Provider callback only (also supports DI-aware provider callback) |
| Register controller and explicit local mapper | AddSingleton(config), AddScoped<IMapper, Mapper>, AddCraftControllers | One AddCraftControllers(configureMapping) call |
| Inject a CRUD query repository | IQueryReadRepository + IRepository, although both normally resolve to one instance | IQueryRepository combining those same capabilities; existing split overload remains |
| Default-key query controller bases | Explicit fifth key type for CRUD query controller (third for query-only) | Four generic arguments (two for query-only), matching other default-key controller/client families |
| Role-only SSR and semantic components | Already supported, but demonstrated inside the comprehensive sample | Standalone page and dependency regression without permission or UI-vendor packages |

The changes are additive; no previous registration, explicit-key override,
split-repository controller or custom mapper path is removed. The combined
interface is implemented by existing QueryRepository and query test doubles,
not a new repository engine. All aliases resolve the same scoped instance.
The mapping convenience overload creates a local configuration at registration,
uses a scoped IMapper, and refuses to silently overwrite an already registered
mapping configuration or mapper. Existing custom registrations use the
original parameterless AddCraftControllers.

The small sample uses three direct Craft references (controller, HTTP client,
semantic primitives), three Craft setup calls and no additional per-entity
repository implementation or forwarding CRUD actions. TestServer, the SQLite
provider, native authentication and ASP.NET Core hosting are separately visible
and intentionally not counted as Craft setup. The no-feature registration is
covered with a real plain entity and both provider callback variants.

## What should remain explicit

- Provider/connection, migrations, indexing and deployment policy.
- Feature selection. BaseEntity implements concurrency and soft-delete contracts;
  use IEntity directly for truly plain data, or enable matching features.
- Request DTO validation, write allowlists and server query projections/aliases.
  Automatic entity exposure, all-column filters or inferred grant policies would
  be simpler to type but less safe and predictable.
- Role/capability policy, authoritative tenant membership, scope, and credentials.
  Simple role apps must not install permission or multi-tenant infrastructure.
- Native host middleware, UI render mode and original ETags on writes.
  Do not generate hidden authentication, precondition refresh or write retries.

## Remaining opportunities

1. Try the sample in an external, package-based app after versioned NuGet
   packages are available; the current audit uses project references.
2. Evaluate a small dotnet new template or scaffolder that emits explicit,
   editable source (model, context, DTO, registration, controller and typed
   client) after we stabilize the public signatures. Do not generate secrets,
   deployment assumptions, blanket query policies or unreviewed migrations.
3. Audit the more complex opt-in profiles separately: persistent Identity and
   tenant setup, generated permission catalog and delegated admin, production
   migrations, cookie/MFA/OIDC and external deployment. Catalog exercises
   these integrations but is not a first-run deployment template.
4. Assess whether DTO mapping and a fixed query projection can share explicit
   source-generation declarations without introducing a runtime dependency,
   losing field-level control or relying on unverified provider translations.
   No generator was introduced as part of this audit.
5. The typed client still takes an IMapper even for already typed DTOs, in
   keeping with the shared injection pattern. Native HttpClientFactory is
   sufficient for most applications; revisit small mapper-free/read-only
   overloads only if real consumer use warrants them.

The clean example proves the baseline and a selected opt-in profile, not full
production deployment or native AOT. See the root TODO for unresolved work.
