# Reference catalog (P0 / P1.1–P1.3 / P1.5 / P2.1 / P2.2)

A small product catalog with a category field and prices in integer cents. Run from the repository
root with the .NET 11 SDK:

```sh
dotnet run --project Samples/Craft.Catalog --configuration Release
dotnet test --project Tests/Samples/Craft.Catalog.Tests/Craft.Catalog.Tests.csproj --configuration Release
```

The executable creates an **in-process ASP.NET Core TestServer** and a fresh relational SQLite
database, applies the checked-in initial EF migration, and uses Craft's typed HTTP service
to create products, search by category/name, sort, page, delete and restore a row. It requires no
secrets, server installation or listening port. All data is ephemeral; the default demo client uses tenant 1. The tests also use a separate tenant/user.
The test-only authentication handler is deliberately not usable as a production credential flow;
do not copy it into a listening host. The P1.5 local bearer endpoints run in the isolated test host; deployment and Blazor integration remain host/future work. Durable membership and JWT session validation now use a separate global security context.

## Consumer setup

- [Product](Models/Product.cs) opts in to audit, soft deletion and concurrency with existing contracts.
- [CatalogDbContext](Data/CatalogDbContext.cs) inherits CraftDbContext and defines DbSets and two
  field lengths. [CatalogSession](CatalogSession.cs) configures provider and features through the
  normal fluent APIs, registers one query-enabled repository and the normal controller services.
- [ProductsController](Controllers/ProductsController.cs) declares allowed DTO fields/operators,
  a projection, and an explicit tracked-update mapping. Queries return a fixed DTO shape.
- [ProductsService](Client/ProductsService.cs) is a small interface and one-line derived implementation.
  In a listening application register the typed interface/implementation with standard
  AddHttpClient and appropriate host authentication; the sample supplies a TestServer client.
- [Program](Program.cs) builds transport-neutral QueryRequest snapshots and calls the HTTP API.
  Search projections omit ETags (server expression stays translatable); GET the individual resource
  before edit and retain its original response ETag. Do not retry ambiguous writes automatically.

The migration uses the same feature composition through a design-time factory. To add a model
change, install the EF tools matching .NET/EF 11, then run:
```sh
dotnet ef migrations add YourChange --project Samples/Craft.Catalog --context CatalogDbContext --output-dir Data/Migrations
```

The xUnit v3 suite verifies migration application, ordinary typed CRUD, grouped and escaped
query construction, serialization, page/count/any
consistency, denied field aliases, soft delete/restore, stale ETags, unauthenticated requests,
structured validation, safe unexpected failures and atomic audit rollback. Run the existing
provider-specific suites for SQL Server and PostgreSQL; this sample's local provider is SQLite.

## Shared ASP.NET Core integration (P1.1)

The [quote endpoint](Controllers/QuoteEndpoints.cs) is an authenticated versioned minimal API
using the same read repository as MVC and the shared Result-to-ProblemDetails adapter. Its quantity
validation returns 400 with field errors and a stable application error code; a missing product
returns 404. Native OpenAPI is enabled only in this in-process host, and its document requires
demo authentication. The tests check the actual DTO schemas, both endpoint styles, and unauthorized
requests. See [Craft.AspNetCore](../../Source/Web/Craft.AspNetCore/README.md) for explicit host policies.

## Multi-tenancy (P1.2)

The sample keeps one relational database and adds tenant ownership to Product. The second checked-in
migration backfills any original single-tenant demo products and audit identities to tenant 1; do
not copy this ownership backfill to an existing production system without an explicit migration plan.
The in-process demo uses Catalog-Demo 1/2 to simulate authenticated actors and Catalog-Tenant
main/other to select a candidate. The independent persisted membership policy authorizes only each
actor's own tenant; disabled and unauthorized candidates fail 403. These headers are **test-only**,
never production credentials. Controllers and quote endpoint require an established scoped tenant;
the OpenAPI document remains authenticated but does not require tenancy. CatalogAuditContext uses
ICurrentTenant<long> and stable subject IDs for invariant audit attribution (new records use IDs 1/2 rather than demo usernames). Audit inspection is privileged test/setup
code, not an exposed tenant-wide endpoint. See [Craft.MultiTenant](../../Source/Security/Craft.MultiTenant/README.md)
for shared/database-per-tenant registrations, jobs, and limitations.


## Durable identity and sessions (P1.3)

[CatalogSecurityContext](Data/CatalogSecurityContext.cs) inherits the optional global security
context. Its independent migration creates global Identity account tables, directory,
memberships, hashed refresh tokens/families and access-token revocations. The in-process
sample keeps both SQLite databases open and ephemeral, seeds two global test accounts and
their memberships, and generates an ephemeral signing key. With an Authorization header,
the sample selects real CraftBearer validation (never falls back to the demo scheme).
SecurityTests adds a password to an isolated seeded test account and exercises the real POST sign-in endpoint, bearer access, refresh rotation/replay and current membership removal. No listening
credential endpoints or hardcoded production signing keys are installed.

For security schema changes:
```sh
dotnet ef migrations add YourSecurityChange --project Samples/Craft.Catalog --context CatalogSecurityContext --output-dir Data/SecurityMigrations
```

See [Craft.IdentityEF.Security](../../Source/Data/Craft.IdentityEF.Security/README.md) for production
host responsibilities and session APIs.

## P1.5 security lifecycle and P2.1 configuration

The test host explicitly maps the POST-only security routes and applies native rate limiting.
Only the isolated regression test assigns a password; the executable has no hardcoded production
credentials. The additive security migration creates the credential-free security-event table.

CatalogSession obtains repository limits from its host configuration via
`AddCraftOptions<RepositoryOptions>(configuration, "Catalog:Repository")`. The in-memory
sample provider supplies a maximum page size of 50; a real host can use its normal JSON,
environment or other configured providers. Existing repository validation still applies.
See [Craft.Configuration](../../Source/Infrastructure/Craft.Configuration/README.md).

## P2.2 partitioned cache

The Catalog registers a private in-process cache and ITenantCache using the established
tenant context. The quote endpoint reads the currently authorized product before caching a
derived quote keyed by the current price, quantity and ID. The sample's tests verify price
changes, missing/deleted products and cross-tenant isolation. This deliberately shows
versioned cache-aside without adding repository interceptors or automatically caching requests.
See [Craft.Cache](../../Source/Infrastructure/Craft.Cache/README.md) for the native
distributed provider option and explicit invalidation boundaries.

## File storage (P2.3)

The [file routes](Controllers/FileEndpoints.cs) demonstrate a raw stream body and a private
local directory selected by the host. The same tenant membership policy protects upload,
metadata, download and delete; other-tenant IDs return 404. Upload via
`POST /api/v1/catalog/files?fileName=report.txt` with an octet-stream body, retrieve metadata at
`GET /api/v1/catalog/files/{id}/metadata`, download the attachment with `GET /api/v1/catalog/files/{id}`
and delete the object with `DELETE /api/v1/catalog/files/{id}`. The sample allows only .txt and .pdf
names, up to 1 MiB actual bytes, with no inline rendering. File names/extensions are not content
inspection. The in-process host creates a unique temporary storage root and cleans it at disposal.
No production identity, malware scanning, storage quota, multipart or resumable upload is implied.
See [Craft.Files](../../Source/Infrastructure/Craft.Files/README.md) for stream ownership,
provider/deployment constraints and registration.

## Logging (P2.4)

CatalogSession registers optional Craft.Logging with a native Serilog console sink (host-configured
Error level) and places provider-neutral Craft request logging before exception handling/routing.
A caller can supply an explicit logger configuration callback for in-process testing.
The sample uses the server TraceIdentifier in its existing audit context; response correlation
headers, ProblemDetails traceId, request events and authorized audit attribution agree without
any logging/EF/audit package coupling. Dedicated tests capture real Serilog events, assert
validated request metadata without route values/body/query/headers, and check audit correlation.
See [Craft.Logging](../../Source/Infrastructure/Craft.Logging/README.md) and
[Craft.AspNetCore](../../Source/Web/Craft.AspNetCore/README.md#request-logging-p24) for opt-in setup;
the sample's credentials, sinks and policies are not production deployment recommendations.


## Transactional outbox (P2.5)

The existing Product controller stages a versioned `ProductPriceChanged` domain event when an
authorized price update is accepted, before the tracked repository saves. A new additive EF
migration creates only the outbox table/index. The same business transaction persists the
product, event and audit; a stale ETag cannot enqueue another change. The sample enables
`UseTenantOutbox<long>()` and registers its demonstration publisher as the ordinary-event
fallback of Craft.Jobs. The publisher logs metadata only, not actual broker or notification
delivery. Tests demonstrate no cross-tenant delivery or duplicate dispatch after
acknowledgement. See [Craft.Outbox](../../Source/Data/Craft.Outbox/README.md).

## Durable jobs (P2.6)

Program.cs stages a typed quote eviction job in the trusted main tenant and commits before
calling the manual tenant worker. The worker polls the authorized demo tenants, re-resolves
their active directory identities and dispatches the old price event and job. The job
removes one exact cache key in its established tenant; repeated eviction is safe. A sample
test verifies that the other tenant's same cache key is untouched. No additional migration
is needed; manual polling lets the reference host apply migrations first.
See [Craft.Jobs](../../Source/Infrastructure/Craft.Jobs/README.md).

## Email delivery (P2.7)

The sample registers Craft.Emails with an in-process demonstration provider, composes
AddEmailDelivery with its existing tenant jobs, and stages a typed rendered product-update
email using IEmailQueue in the same committed unit as the quote eviction. The worker
establishes trusted tenant identity before the provider accepts the message. The sample
capture stores only delivery ID and tenant key; no real email is sent, and no external
credentials or additional migration are used. The integration test checks that another
tenant's dispatcher cannot deliver the email.
See [Craft.Emails](../../Source/Infrastructure/Craft.Emails/README.md) and
[Craft.Emails.Jobs](../../Source/Infrastructure/Craft.Emails.Jobs/README.md).

## Notifications (P2.8)

Catalog opts into tenant notification storage with an additive migration, registers the in-app
provider and fake email adapter, then composes notification jobs with the existing worker.
Program opts into email through authenticated self-service preferences, stages one request with
two channels, commits, polls and reads the inbox. No network mail is sent.

`/api/v1/catalog/notifications` exposes authenticated tenant-scoped list/unread, mark-read,
dismiss and exact default/category preference GET/PUT. No user/tenant ID or arbitrary destination
is accepted by these endpoints; no public producer exists. The demo resolver supports only the
known demo user in its own tenant. See [Craft.Notifications.Jobs](../../Source/Infrastructure/Craft.Notifications.Jobs/README.md).

## Scoped permissions

Catalog declares product Read/Create/Update/Delete/Approve using the optional source generator.
Its security database migration adds scoped permissions; the isolated sample explicitly provisions
the catalog and tenant roles. /api/v1/catalog/permissions/snapshot returns the current user's
compact UI snapshot; /api/v1/catalog/permissions/roles and related routes enforce delegated
administration. /api/v1/catalog/access/page illustrates role-only access, and /approve
under that group illustrates custom permission access. Product routes enforce server-side read
and mutation capabilities (including batch operations and queries). These demonstration roles,
accounts and provisioning are not a production deployment policy.

The product controller uses a single `RequireCrudPermissions` attribute with generated codes,
plus its existing tenant requirement. No forwarding action overrides are required. The Catalog
viewer role has Read only; tests exercise all inherited reads, queries, mutations and batches,
including restoration. Catalog retains its original rule that writes also require Read.
The permission schema and migrations are unchanged by this simplification.

### P3.1 static SSR browser reference

The isolated TestServer also maps:

- GET /browser/sign-in — native Razor form with antiforgery token
- POST /browser/session/sign-in — Identity password sign-in with lockout (no GET login)
- GET /browser/catalog/{tenant} — tenant membership and independent Read permission;
  generated capability constants drive the compact permission display context
- GET /browser/reader — independent native Identity role-only authorization
- POST /browser/approve/{tenant} — protected demonstration action, no mutation
- POST /browser/session/sign-out — cookie logout with antiforgery

Browser paths select the native Identity application cookie only; the existing API
continues to select bearer/demo authentication, not cookies. The route tenant is a
candidate, not authority: the existing membership middleware validates it on every
protected tenant request. The reference forms use fixed local redirects and native
antiforgery validation. The short-lived nonpersistent cookie is Secure, HttpOnly,
SameSite=Lax and validated against the current security stamp/account on each request.
The test host uses ephemeral Data Protection and no browser default credentials.
Test accounts receive passwords only inside isolated tests. MFA-enabled accounts are
denied rather than bypassing MFA. Local cookie logout clears the browser cookie;
it is not global account/session revocation.

The default Catalog remains an **in-process test-only sample**.
Do not deploy its demo authentication, sample throttling or ephemeral keys. Production
hosts must choose their Identity/MFA or external OIDC flow, shared protected Data
Protection keys, HTTPS/proxy and antiforgery configuration, durable session/revocation
policy, authorized tenant switching, and distributed throttling. Application screens are described below.

### P3.2 Interactive Server and WebAssembly reference

The Catalog links to two explicit interactive render modes (prerendering disabled).
The same component and typed HTTP service live in Craft.Catalog.Interactive; no
server assembly, EF context or request-bound permission evaluator runs in the
browser or circuit. Craft.Blazor supplies the bounded same-origin browser
transport. The real browser cookie authenticates every request; an opaque
identifier binds the component to the cookie session that opened it. It is not
a credential. Native antiforgery is required on every write. Read and Approve
are independently enforced server-side. Native role and compact permission
snapshot display are refreshed every 15 seconds or explicitly, cleared before
explicit refresh and on rejection (periodic revalidation retains the last verified display); late results cannot restore obsolete access. Server
circuits also revalidate account/stamp/role/expiry every 15 seconds. A new
cookie session, even for the same user, cannot operate an old component.
Local POST logout clears the cookie, but does not revoke a copied ticket
before expiry/stamp change.

The optional published-host verification command starts HTTPS on an ephemeral
loopback port, uses ephemeral test credentials and disables demo authentication.
The ordinary sample remains TestServer; neither mode is production-configured.
Run the CI browser smoke test with the published Catalog assembly to exercise
actual Server and WebAssembly rendering, role/capability controls, approval,
ticket replacement and logout. The sample disables WebAssembly trimming for the
reflection-based JSON client; AOT/trimming and production Identity MFA/OIDC,
durable session revocation, proxy and shared key configuration are not claimed.


### P3.4 application screens

Both interactive modes use the same components and request services:

- Permission-aware native navigation plus native role-only authorization, with no added framework registration.
- Real product search/paging and validated create/edit/delete forms through the existing typed query service,
  MVC controller and original ETag. Every read and mutation keeps its existing permission policy.
- Own active tenant selection (first ten in this sample), paged active accounts in the current tenant,
  and delegated role creation, cloning, editing, assignment/revocation and deactivation.
  Grant limits, tenant boundaries, self-assignment and protected application roles are enforced by the existing backend.
  This is not a global account/tenant lifecycle, password recovery or membership provisioning UI.
- Tenant files use the existing private file service and policy (text/PDF up to 1 MiB).
  Browser binary transfers go straight to the same-origin API; only bounded metadata crosses the circuit.
  The opaque file ID is not authorization. This sample uses tenant membership rather than per-file ownership.
- Self-only inbox with read/dismiss and unread count, one notice per bounded JSON response.

All browser API routes, including MVC, require the current cookie, tenant as appropriate,
the component session header, and native antiforgery on non-GET/HEAD requests.
The UI is not an authority: a direct URL may show an application shell, but protected data and
mutations are independently authorized. Browser regression checks exercise both modes,
real writes, role-only denial, tenant isolation, and byte-exact file downloads.
Production file scanning/quarantine, resource-level access, limits/retention, larger streaming,
global administrator policy, identity lifecycle, session revocation and shared host security
configuration remain explicit deployment responsibilities.
