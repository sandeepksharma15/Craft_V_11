# Craft V10 → V11 functional parity and roadmap

P0 baseline: V10 `d7fffd0a7008d810e3c78625b0e7ec33e68249ca`, V11 pre-P0 master
`feb4c2552441430e0e8a8537903ad86740743409`. Read the [architecture review](Craft-V10-Architecture-Review.md)
for the original design rationale and [TODO](../TODO.md) for the implementation backlog.

**Parity means equivalent useful consumer workflows, not binary, namespace or wire compatibility.**
V11 intentionally breaks unsafe or heavily coupled V10 contracts. "Available" means the capability
exists; it is not a claim of exhaustively identical behavior or production certification.

## Project inventory

| V10 library | V11 destination / status | Remaining work / disposition |
| --- | --- | --- |
| Core | Craft.Core — available | Keep results, pagination and read-only actor contracts independent. |
| Domain | Craft.Domain — available | Maintain generic keys, traits and domain errors; HTTP translation belongs outside Domain. |
| Extensions | Craft.Extensions — available | EF helpers now optional in Craft.Data.Extensions. |
| Utilities | Craft.Utilities — available | Document extraction/conversion now optional in Craft.Documents; review legacy KeySafe separately. |
| Expressions | Craft.Expressions — available | Predicate parsing/composition; EF filter helpers now in Craft.Data.Extensions. |
| Data | Craft.Data + Craft.IdentityEF — available/partial | Provider-neutral coordinated save; broader relational tests and hosting adapters remain. |
| Repositories | Craft.Repositories — available | Bounded read/write/queries; explicit disconnected edits and bulk policy deferred. |
| QuerySpec | Craft.QuerySpec + repository/controller/client adapters — available with boundaries | See detailed matrix below. |
| Cache | Craft.Cache — P2.2 | Native memory/distributed cache-aside; explicit global/tenant/user/combined scopes, typed keys, bounded entries and exact invalidation. Provider deployment and durable invalidation remain host-owned. |
| Configuration | Craft.Configuration — P2.1 | Native required-section options, strict binding, startup validation, named options and reload. Secret migration and real external providers remain app-specific. |
| Emails | Craft.Emails + Craft.Emails.Jobs — P2.7 | Scoped provider/SMTP with required TLS, bounded multipart bodies and attachments, typed application templates, durable committed email over existing Jobs/Outbox. Provider-specific delivery/status, identity workflows, large attachments and runtime template adapters remain separate. |
| Files | Craft.Files — P2.3 | Bounded streaming local storage and optional trusted provider contracts, named upload policies, opaque IDs, SHA-256 metadata, tenant scope and authenticated Catalog file routes. Content scanning, V10 migration, attachments, cloud adapters and deployment controls remain separate. |
| Jobs | Craft.Jobs — P2.6 | Typed immediate/delayed outbox jobs, native/manual polling, fresh authorized tenant scopes, retries/dead letters. Recurrence definitions, pending-job cancellation, optional Hangfire/dashboard and user-specific authorization remain separate. |
| Logging | Craft.Logging / Craft.AspNetCore — P2.4 | Native ILogger and optional host-owned Serilog configuration; safe metadata-only request scopes, correlation, response headers and completion/error events. No raw body/header/identity logging or static logger wrapper; sink/telemetry deployment remains host-owned. |
| Transactional outbox | Craft.Outbox — P2.5 | Explicit same-context domain-event staging, separate committed worker, tenant partition and lease-fenced attempts/backoff, dead letters and bounded retention. Destination idempotency, scheduler and delivery adapters remain host-owned. |
| Notifications | P2.8 foundation | Typed provider-neutral channels, delivery-time default/category preferences, optional tenant/user-scoped durable inbox, independent Jobs delivery and email adapter; push/SMS/webhook providers, realtime, delivery receipts and admin/retention remain deferred. |
| Auditing | Craft.Auditing + Craft.Data pipeline — available | Preserve audit opt-in and atomic same-database saves; management endpoints/UI later. |
| CryptKey | Craft.CryptKey — available | Reversible public IDs, not cryptography or authorization. |
| MultiTenant | Craft.MultiTenant — P1.2 available | Scoped trusted HTTP/job context, immutable directory, policy and database routing. Durable directory/membership available via Craft.IdentityEF.Security (P1.3); provisioning and distributed cache invalidation remain deployment integrations. |
| Security | Craft.Authentication + Craft.Identity + Craft.IdentityEF.Security — P1.5 | Global accounts/memberships, durable JWT/family revocation, rotation, security stamp checks, opt-in bearer sign-in/MFA/logout, endpoint throttling, audit events and cleanup. Administration, MFA enrollment/recovery, distributed controls and external providers remain. |
| Permissions | Craft.Permissions and adapters available | Application-defined roles, ASP.NET Core enforcement, IdentityEF storage, generators and Blazor integration. Review starter grants before deployment. |
| Controllers | Craft.Controllers — available | Shared Result/Domain error mapping and explicit native host policies available P1.1. |
| HttpServices | Craft.HttpServices — available | Core Result outcomes plus HTTP metadata; host auth and streaming contracts later. |
| Middleware | Craft.AspNetCore — available P1.1 | Framework-native shared ASP.NET integration; host-specific policies remain explicit. |
| OpenAPI | Native host OpenAPI — available P1.1 | Catalog endpoint DTO/schema tests; expose documents intentionally. |
| Hosting | [Application starters](../Templates/README.md) available | Three anonymous layouts plus Identity, Aspire and Enterprise. Enterprise separates account and business databases and supports typed master-detail generation. Hosts own deployment policy. |
| UiComponents | Craft.Blazor.Components and Craft.Blazor.CSS available | Neutral components, native CSS and a separate optional MudBlazor adapter. |
| UiBuilders | [Grid](Craft-Grid.md) and adapters available | CraftQueryGrid connects to HTTP query services. Check application-specific filters and writes separately. |
| AppComponents | [Craft.Blazor.Application](Application-Foundation.md) available | Workspace, CRUD screens and generated modules. See [deployment limits](Library-Review.md). |

KeySafe is V10 tooling rather than a foundational library. Test host/integration test roles are
represented by reusable fixtures, real HTTP/provider tests and the P0 reference catalog.

## QuerySpec consumer workflows

| V10 capability | V11 equivalent | Decision |
| --- | --- | --- |
| EntityFilterBuilder and expression criteria | QueryBuilder/FilterGroupBuilder, typed aliases and JSON values | Available for allowed fields/operators; nested AND/OR supported. |
| SortOrderBuilder | OrderBy, stable secondary sorting, bounded paging | Available; use one-based pages. |
| SqlLikeSearchCriteriaBuilder | Search groups (OR inside, AND across); LIKE/NOT LIKE with escaping | Available; provider collation still determines matching. |
| JSON query transport | QueryRequest snapshot, standard JSON; SearchAsync/QueryCountAsync/QueryAnyAsync | Available; V10 JSON is not compatible. |
| Trusted expression Where | Query<TEntity> on server | Available; never deserialize arbitrary executable expressions from HTTP. |
| QuerySelectBuilder, dynamic selection and SelectMany | Fixed DTO projections on server | Deferred: design explicit allowlisted shape/field authorization and cardinality only for real consumers. |
| Includes, automatic graph discovery | Explicit server includes/default detail paths | Intentionally no arbitrary client navigation strings or graph discovery. |
| Tracking, split queries, global filter disabling | Server execution settings | Intentionally not on wire; never permit tenant/soft-delete bypass. |
| GetOne/GetAll routes | Item GET, bounded search/list/count/any | Review selected frontend needs; do not introduce unbounded routes. |
| DeleteByQuery | Explicit authorized item/batch deletes | Deferred; define audit/concurrency/authorization and transaction semantics first. |
| Post-processing delegates | Application-owned logic | Intentionally excluded from wire. |

The V10 CraftDataGrid builds queries using advanced filters, column sorting and a custom builder
callback. The P0 catalog tests exercise the corresponding V11 pipeline with DTO-based typed
selectors, nested groups, search groups, deterministic sorting, JSON round trips, page/count/any,
soft-deleted rows and server rejection of unapproved fields. The sample does not port the UI.

## Milestones and acceptance

- **P0 — Foundation:** reconcile TODO, dependency boundaries and regression gate; runnable
  [catalog sample](../Samples/Craft.Catalog/README.md) and end-to-end xUnit v3 tests.
- **P1 — Complete secure web and tenant model:** shared ASP.NET error translation/policies,
  tenant resolution/stores/extraction, durable authentication integration and permissions.
  Design global accounts with tenant membership first; tenant-local users are a separate decision.
- **P2 — Infrastructure and reliability:** configuration, cache, files, logging; transactional outbox
  before reliable jobs/email/notification delivery. Use adapters only when needed.
- **P3 — Blazor:** basic component/host auth integration, data/card grids, forms and feature screens.
- **P4 — Distribution:** optional hosting composition, NuGet verification, templates and migration guide.

Gate every milestone on consumer setup in a sample, applicable xUnit v3/unit and relational tests,
solution build, dependency/coverage checks, documentation and reviewable master integration.
Do not treat a passing sample as proof of production readiness; verify each selected provider and host.
