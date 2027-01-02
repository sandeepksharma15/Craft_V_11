# Craft integration TODOs

## Phase J status

- [x] Provider-neutral AI sessions, chat and embeddings, search grounding, document assistance, structured responses, read-only tools, budgets and Blazor chat.
- [ ] Hosts select approved models and data policies, manage credentials, implement persistent quotas, test provider capabilities and monitor usage.

## Phase I status

- [x] Dynamic facets, escaped highlights, dictionary expansion, saved searches and alerts, aggregate analytics, pgvector and hybrid ranking.
- [ ] Hosts provision PostgreSQL schema upgrades, choose a model, reindex records, define alert cadence and configure idempotent notification delivery.

## Phase H status

- [x] Ranked search, PostgreSQL full text and trigram matching, authorized suggestions, document projection, background sync and starter examples.
- [ ] Each host must provision search storage, implement live record authorization, feed versioned changes and reconcile missing updates.

## Phase G status

- [x] Version-specific metadata and review, scoped access, bounded previews, private files, retention, holds and recoverable deletion.
- [ ] Hosts own database migrations, tenant mapping, upload scanning, purge scheduling, orphan reconciliation and audit retention.

## Phase F status

- [x] Versioned approvals, delegation, history, queued notifications and escalation with a shared purchase example.
- [ ] Hosts must map trusted reviewers, apply workflow migrations, test concurrent decisions on their provider and monitor overdue work.

## Phase E status

- [x] Reusable report definitions, group and grand totals, HTML, PDF, Excel, optional scheduled mail and work-order examples in all starters.
- [ ] Host deployment owns subscription authorization, recurrence policy, attachment privacy and a suitable licensed font for each locale.

## Phase D status

- [x] Craft.FeatureManagement, stable account rollouts, plan and scope allowlists, permission checks, audited workspace limits and stale-tab verification.
- [ ] Connect each production host to its own trusted subscription source and set feature history retention.

## Phase C status

- [x] Typed workspace defaults, scoped account and tenant language, French and Arabic shell resources, generated display formatting and migration.
- [ ] Provide domain-specific translations and localized validation for each consuming application.

## Phase B status

- [x] Ship optional Craft.Idempotency and protect Enterprise creates including typed and child records. Verify competing requests, recovered drafts, permission changes, expiry and rollback.
- [ ] Apply consumer receipts where a worker controls the destination transaction. For external effects agree a deduplication contract with the destination.

## Phase A status

- [x] Check Enterprise records migrations before declaring readiness. Test upgrade from the base records schema and keep liveness independent.
- [x] Surface validation and conflict responses, distinguish uncertain writes and guard repeat submissions in the current editor.
- [x] Correct the lower bound of generated page totals and page the account-backed workspace inbox.
- [x] Define explicit account closure behavior for the two Enterprise stores. See [readiness](docs/Readiness.md) for deployment checks.
- [x] Evaluate durable, scoped idempotency for creates and consumer receipts. Do not replay uncertain writes automatically.
- [ ] Host owners must decide retention, review and legal hold policies. Data transfer, erasure and anonymization across services require an approved process.

## Earlier integration decisions

Accepted direction, 30 October 2026: Craft.Core is independent of EF/ASP.NET. Application outcomes use Result/Result<T>; HTTP successes return typed payloads and HTTP failures use ProblemDetails. Breaking changes are intentional. These tasks belong to future projects, not unfinished Core implementations.

## Craft.Data

- [x] Introduce the EF DbContext/persistence contracts here only where they add value; do not restore IDbContext or EF references in Core.
- [x] Coordinate tenant validation, soft delete and stamps before audit capture; save business changes and finalized audit rows in one database transaction. Integrate the current auditing implementation through an optional adapter and remove competing context save coordinators.
- [x] Define restore/permanent-delete APIs, cascades/orphans, filter composition and bulk-operation policies. Restoring deleted rows must not bypass tenant isolation.
- [x] Define transaction/retry and concurrency contracts; repositories share the context transaction and expose optional deferred saves.
- [x] Reject offsets outside EF's Int32 range rather than truncate. Enforce page-size limits in repositories and on HTTP query requests.
- [ ] Add cursor pagination or snapshot-consistent totals only when needed. QuerySpec pages use separate count and item reads.
- [x] Run provider smoke tests for persistence/repositories on SQL Server and PostgreSQL in CI (baseline run #161).
- [ ] Extend provider validation for new integration features and app-specific migrations/constraints, cancellation, tenant isolation and concurrency. SQLite controller/sample tests are not substitutes for provider-specific tests.

## Web / ASP.NET integration

- [x] Controller CRUD and query endpoints return typed payloads/ProblemDetails; use appropriate 200/201/204 responses.
- [x] Provide reusable Result<T>-to-HTTP translation for application-owned outcomes in shared ASP.NET integration; do not recreate ServerResponse envelopes.
- [x] Define one explicit ErrorKind-to-HTTP policy, including mixed error kinds, field-targeted validation errors and stable application error codes. Do not infer severity from enum ordinal or map every timeout to 408.
- [x] Craft.Controllers centrally handles unexpected errors with safe ProblemDetails, trace IDs and cancellation semantics.
- [x] Extract shared host integration for MVC and minimal APIs; preserve safe handling and correlation.
- [x] Integrate existing Domain exception error information deliberately; avoid duplicating error catalogs or making Core depend on Domain.
- [x] Add typed client support for success/page payloads and ProblemDetails, preserving unknown problem extensions and handling non-JSON/network failures.
- [x] Cover actual endpoint DTOs in native OpenAPI through the reference catalog.
- [ ] Complete pagination validation/limits review and source-generated JSON/publish coverage for consuming applications. No custom pagination converter should be necessary.

## Security / MultiTenant

- [x] Implement read-only HTTP ICurrentUser<TKey> in Craft.Authentication, with explicit generic registration and missing/malformed identity handling.
- [x] Implement trusted scoped ICurrentTenant<TKey> resolution for authenticated HTTP endpoints, host-controlled non-HTTP scope establishment, and concurrent cross-request isolation.
- [x] Connect tenant directory and access policy to global durable account memberships with activation/expiry.
- [x] Establish trusted system job tenant scope and revalidate active tenant/key before execution (P2.6).
- [ ] Define optional actor-specific job authorization metadata and reauthorization policy; system jobs do not impersonate users.
- [ ] Keep JWT/token access, claims/roles/permissions, profile lookup and trusted identity establishment in explicit Security contracts; no SetCurrentUserId on Core's read interface.
- [x] Separate tenant selection, authoritative directory activation, and membership policy; retain server-side authorization.
- [x] Add durable tenant membership policy for authenticated global accounts.
- [ ] Complete permission policy and authorized account/membership administration. UI visibility must never substitute for server-side authorization.
- [x] Establish tenant context before HTTP persistence/auditing; demonstrate IAuditContext adaptation in the catalog without a Core dependency on Auditing.
- [ ] Integrate trusted tenant/user establishment with the later background-job execution framework.

## Composition and verification

- [ ] Prefer explicit feature registration. Introduce assembly scanning only for a demonstrated need, with lifetime-conflict and trimming behavior defined; removed DI marker interfaces are not registrations.
- [x] Add the runnable reference catalog with EF migrations, structured validation, safe HTTP failures, paging, concurrency, soft-delete/restore and transactional auditing. Nullable Result success remains covered in Craft.Core tests; reusable HTTP translation remains P1.
- [x] Enforce Core's dependency boundary and complete line/branch coverage in CI; keep future integrations optional.

## Authentication / Identity split (16 November 2026)

- [x] Implement a shared durable ITokenRevocationStore; retain revocations through expiration plus skew and fail closed on store outages. In-memory registration is development-only and loses revocations on restart.
- [x] Implement IRefreshSessionStore in optional Craft.IdentityEF.Security: store only unique token hashes, atomically rotate/consume, reject expired/revoked sessions, revoke families on reuse and preserve absolute family expiry. Add concurrent replay/rollback tests before exposing a refresh endpoint.
- [x] Introduce Craft.IdentityEF with shared Craft.Data persistence and restrictive soft-delete relationships for global accounts.
- [ ] Complete LoginHistory mappings/lifecycle and authorized membership administration; base Craft.Data must not require JWT or Blazor services.
- [ ] Complete interactive Blazor integration using validated framework authentication state and protected cookies/OIDC as appropriate. P3.1 verifies static SSR; P3.2 adds both native interactive render modes and live cookie-bound API integration. Never authenticate ReadJwtToken output, pass tokens in URLs, block on AuthenticationStateProvider, or expose GET sign-in/sign-out. Define circuit revalidation and production sign-out semantics.
- [ ] Add explicit external OIDC/provider integration separately. Local JWT issuance in Craft.Authentication is optional and is not an authorization-server implementation.
- [ ] Add trusted-origin token acquisition/forwarding only where needed; never forward an incoming cookie token to arbitrary HTTP destinations.
- [ ] Hosts must configure authorization, deployment-wide throttling, MFA enrollment/recovery policy, callback allowlists, trusted proxy/IP handling, TLS and safe error handling. P1.5 supplies local bearer endpoints, lockout, TOTP verification and local throttling.

## Craft.Data rewrite (16 November 2026)

- [x] Shared regular/Identity context pipeline; explicit soft delete/restore/permanent delete; independent named tenant/soft-delete filters; tenant write protection; concurrency and versions; transactional auditing adapter.
- [x] Move tenant feature into optional Craft.MultiTenant, retaining fluent registration and Core identity contract. Add trusted scoped resolution and fail-closed tenant database routing. Keep provider/Identity/Auditing dependencies out of the tenancy package.
- [ ] Verify production tenant directory/storage, provider-specific key collation and per-tenant DB provisioning/migration deployment; configure unique canonical IDs and optional database-level isolation.
- [x] Keep globally unique Identity accounts and durable tenant directory/memberships in Craft.IdentityEF.Security. Global account tables are intentionally not tenant-isolated.
- [ ] Design a separate store/uniqueness policy only if host requirements need duplicate per-tenant usernames.
- [x] Implement the existing refresh-session persistence contract atomically in Craft.IdentityEF.Security, including replay/family revocation and concurrent rotation tests. The P1.5 refresh endpoint uses opaque rotating secrets; no legacy raw-token entity is reinstated.
- [ ] Put provider-specific tuning, connection validation, materialized views and provider health checks in optional provider/hosting integrations. Do not install SQL Server, PostgreSQL, MySQL or Aspire packages in base Craft.Data.
- [ ] Keep deployment migrations, distributed migration coordination and seed orchestration in hosting/deployment tooling. Prefer EF native seeding/factories over competing Craft abstractions.
- [x] Keep query specifications in Craft.QuerySpec and EF execution in Craft.Repositories.
- [ ] Define tenant predicates, audit behavior and soft-delete semantics before introducing bulk APIs.
- [x] P2.5: optional transactional domain-event outbox stages explicitly in the same context/transaction, dispatches only committed rows in separately authorized worker scopes; no external publication in save callbacks.
- [ ] Add provider execution-strategy helpers only with fresh-context replay and application idempotency/ambiguous-commit contracts. Context pooling requires a separately designed resettable tenant/feature lifetime model and is currently unsupported.

- [x] Run the existing Data and Repositories provider smoke tests against disposable PostgreSQL 17 with stable Npgsql 11.0.0. Keep production packages provider-neutral and leave broader compatibility covered by the separate relational validation item.

## Craft.Repositories migration (17 November 2026)

- [x] Add materialized read interfaces, explicit tracked editing, default autoSave=true with optional deferred commits, configured default includes, bounded collections/batches and checked Page<T> execution.
- [x] Keep soft deletion, tenant enforcement, versions, concurrency and auditing in the context pipeline. Repository saves commit the entire shared context; no independent per-repository transactions or automatic detachment.
- [x] Keep fail-fast repository stubs in Craft.Testing.Repositories; relational tests remain authoritative.
- [x] Migrate Craft.QuerySpec separately with explicit projections/includes/filtering, cancellation, deterministic sorting and enforced limits. Do not restore unrestricted client-controlled filter bypasses or automatic graph traversal.
- [ ] Add cursor pagination and composite/keyless query services only with explicit contracts; current generic repositories require a single mapped Id key.
- [ ] Design explicit DTO patch/disconnected editing APIs with allowed fields and original concurrency tokens before offering detached replacement updates. Do not lose original audit values or silently mark entire graphs modified.
- [ ] Put bulk update/delete APIs in a dedicated opt-in integration with tenant/audit/soft-delete semantics. SQL bulk operations must not masquerade as tracked repository operations.

## Craft.Controllers migration (17 November 2026)

- [x] Explicit create/update/response DTOs, tracked edits, opt-in restoration endpoints, bounded atomic batches, authenticated defaults, resource authorization hooks and original-token If-Match preconditions.
- [x] Safe centralized unexpected-error handling, cancellation propagation and real HTTP/SQLite tests for routing, validation, audit rollback and concurrency.
- [x] Add reusable Result<T>/Domain-exception HTTP translation to shared Craft.AspNetCore integration (usable by MVC and minimal APIs); keep Core independent. Provider-specific constraint classification belongs in optional persistence/provider adapters, never raw-message parsing or provider packages in controllers.
- [x] Document opt-in native host policies (explicit URL versioning, rate limiting, body limits, antiforgery, CORS ETag exposure and OpenAPI) in Craft.AspNetCore. Verify native OpenAPI against catalog DTOs and verify explicit CORS/limiter behavior.
- [ ] Authentication/Blazor: P3.1 validates the static SSR browser cookie/antiforgery flow in TestServer. P3.2 adds bounded interactive API transport; production host/reverse-proxy limits and any required API version negotiation remain.
- [x] Add projection-backed QuerySpec collection endpoints with bounded pages and existing EF filters. Applications must scope any additional row-level visibility before querying. Entity ETags do not version independent related collections automatically.
- [ ] Permanent deletion, mixed-operation transactions, JSON Patch, idempotency keys and bulk APIs require explicit application contracts; do not expose them automatically from the generic controller base.
- [ ] Add grouped, bounded tracked ID loading to reduce batch-controller read round trips without bypassing tenant/application filters.

## Craft.HttpServices

- [x] Interface-based read/CRUD/soft-delete and combined query contracts, including default-key variants and typed HttpClientFactory registration examples.
- [x] Group implementation into Abstractions, Services, Models and Options without breaking public namespaces.
- [x] Preserve HTTP failures when error bodies are invalid/oversized; validate batch IDs/models/tokens locally; preserve caller cancellation and bounded response ownership.
- [x] Document trusted handler lifetimes, CORS, cookie/antiforgery requirements and metadata-based serialization setup.
- [ ] Server contract required: conditional-read caching cannot use the current no-store/write-only ETag contract. Define representation versions and user/tenant cache partitioning first.
- [ ] Server contract required: automatic write retries need durable idempotency-key/replay handling to avoid duplicate committed writes after timeouts.
- [ ] Streaming client contract required: P2.3 Catalog exposes authenticated bounded raw uploads and attachment downloads; generic HttpServices remains bounded JSON. Design explicit stream ownership, request/response limits and partial-transfer semantics before adding streaming clients.
- [ ] Host integration required: authentication/antiforgery handlers need the selected browser/server identity and token flow, trusted origins and circuit/request ownership. Do not guess credentials or singleton token storage.
- [x] Shared server schema: Craft.AspNetCore emits errorCodes for selected 4xx application errors and standard field validation errors. HttpServices preserves extensions. Typed client interpretation of untrusted codes remains application-owned.
- [ ] Application publish validation required: Native AOT needs complete DTO metadata and AOT-compatible mapping, verified in a consuming application. JsonOptions already accepts a generated resolver; this is not a claim of end-to-end AOT support.


## P0 foundation and follow-up (22 December 2026)

- [x] Record the [V10–V11 parity matrix](docs/Craft-V10-V11-Parity.md); preserve bounded client-built QuerySpec and explicit server projections.
- [x] Move EF-only helpers into optional Craft.Data.Extensions with named-filter safeguards; isolate document processing in Craft.Documents. Preserve existing helper namespaces and coverage gates.
- [x] Add foundation dependency CI checks and catalog regression tests for realistic client queries, migration, concurrency, structured failures and audit rollback.
- [x] Remediate identified NuGet advisories GHSA-47j5-f64q-w7xc, GHSA-fq9x-gv3c-8fxr and GHSA-jhxf-6qff-p2jg with .NET 11.0.1 package/runtime fixes and CI SDK 11.0.101. Do not suppress warnings.
- [ ] Deployment: verify installed/shared and self-contained runtimes are patched; re-audit dependency advisories before release.
- [ ] Review legacy KeySafe configured-IV encryption before migrating configuration secrets; do not use it for new designs.
- [ ] P1: shared ASP.NET integration, trusted tenancy/identity and permissions. Extend the catalog as those features land; production authentication and UI remain deliberately outside P0.

- [x] P1.1: shared Craft.AspNetCore Result/Domain error policy, EF-specific 412 compatibility, explicit host policy examples and native OpenAPI in the catalog.
- [x] P1.2: optional Craft.MultiTenant; explicit HTTP membership gate, tenant scope, database routing and catalog/provider isolation regression tests.
- [x] P1.3: optional durable Identity/security integration; tenant memberships, refresh-session rotation/replay, access-token and family revocation; patched dependencies and reference catalog.
- [x] P1.4: optional Craft.Permissions contracts, generator and compact snapshots; global EF authorization storage, scoped application/tenant roles, explicit catalog provisioning, delegated administration, native endpoint enforcement and Catalog migration/tests.
  - [x] Consumer simplicity review: opt-in CRUD convention over explicit operation markers, native authorization for every inherited action, one authoritative access read per declared scope/evaluation, shorter standard generic IdentityEF registration, and read-only Catalog HTTP regression.
- [ ] Permissions deployment: production bootstrap/recovery tooling, audit retention, provider migration review, monitoring and optional optimized authorization caching; Blazor controls and navigation remain P3.
- [x] P1.5: optional password/authenticator sign-in, refresh and bearer-only logout routes; Identity lockout, uniform failure responses, endpoint throttling, durable security operation events and bounded retention cleanup.
- [ ] Security operations: authorized account/tenant administration, authenticator enrollment/recovery and other MFA providers, distributed throttling/proxy and TLS hardening, audit retention/access policy, and production database migration/backup/recovery. Browser cookies/antiforgery and external OIDC remain separate.

## P2 infrastructure

- [x] P2.1: optional Craft.Configuration, native required-section binding, strict keys, startup/annotation/custom validation, named options and reload semantics; Catalog integration and configuration-specific dependency/coverage gates.
- [ ] Configuration deployment: migrate legacy ENC:/KeySafe values to protected secret stores; verify app-specific provider credentials, precedence, rotation/outages, and source-generated/AOT configuration in target hosts. No cloud placeholders or custom decryption provider.

- [x] P2.2: optional Craft.Cache; private bounded memory cache and explicit native distributed backend, global/tenant/user/tenant-user typed partitions, async cache-aside, exact invalidation and Catalog regression. Native Redis provider and dependency/coverage CI gates.
- [ ] Cache deployment: design outbox/versioned invalidation for consistency-sensitive projections and queries; verify production provider security, limits, observability and any required native HybridCache/distributed coordination. No wildcard scans, automatic repository/HTTP/auth cache or hidden local layer.

- [x] P2.3: optional Craft.Files; private local streaming storage and trusted provider contracts, explicit upload type/byte limits, opaque IDs, actual SHA-256 metadata, tenant isolation, cancellation cleanup, download/delete and Catalog HTTP regressions. No Blazor, EF or cloud SDK dependency.
- [ ] Files deployment: select application-owned content validation/quarantine and malware scanning policy, fine-grained file authorization, storage quotas/request limits, ACLs, retention/crash recovery and backup/restore. Plan V10 file/metadata migration and database attachment/outbox consistency. Provider-specific signed URLs, cloud adapters, thumbnails, Blazor UI, multipart/range/resumable transfers and production provider tests remain separate.

- [x] P2.4: optional Craft.Logging native host-owned Serilog configuration and scoped ILogger, provider-neutral Craft.AspNetCore correlation and metadata-only completion events; shared exception diagnostics omit raw exception content; Catalog correlation regression and dependency/coverage gates.
- [ ] Logging deployment: select sinks, verify filtering/redaction of third-party/application logs, retention/access controls, backpressure/outage/flush and rotation/remote credentials; configure standard distributed tracing/metrics across save/job/delivery paths. No automatic body/header/identity capture, audit persistence or custom logger framework.


- [x] P2.5: optional Craft.Outbox, explicit IDomainEvent enqueue, atomic relational writes, validated global/tenant scope, conditional expiring leases with attempt limits/backoff, dead-letter metadata/replay and bounded published retention; Catalog additive migration and price-change delivery, SQLite/SQL Server/PostgreSQL tests and dependency/coverage gates.
- [ ] Outbox deployment: select and run trusted polling/scheduling for authorized tenants and routed databases; implement destination-specific idempotency/inbox, retry/lease timeout and clock policies, dead-letter authorization/alerts, backlog metrics, retention, database controls and outage/recovery drills. No exactly-once, strict ordering, automatic aggregate scanning, or guaranteed delivery after exhaustion. P2.6 provides native polling and Catalog cache invalidation; P2.7 adds durable email and P2.8 adds notification adapters on this foundation.

- [x] P2.6: optional Craft.Jobs, typed stable registrations, immediate and delayed atomic scheduling over Craft.Outbox, native/manual bounded polling, fresh job scopes with authoritative tenant checks, retry/dead-letter reuse, Catalog tenant cache eviction and provider/coverage tests. No extra job table or migration.
- [ ] Jobs deployment/parity: application-owned recurring triggers and occurrence IDs, authorized tenant paging/routing, system job idempotency, timeouts/monitoring and recovery. Native recurrence, pending-job cancellation/deletion, optional Hangfire integration/dashboard and actor-specific authorization remain separate.

- [x] P2.7: optional Craft.Emails, scoped provider contract and MailKit SMTP with required TLS, validated bounded multipart mail and typed application templates, sanitized results/logging; separate Craft.Emails.Jobs bridge stages immediate/delayed mail in existing business outbox, stable delivery IDs, bounded retries/dead letters, tenant-scoped Catalog demonstration, transport and transactional tests. No new schema or real mail sent by the sample.
- [ ] Email deployment/parity: real SMTP/API provider connectivity, credential rotation, SPF/DKIM/DMARC, recipient authorization/consent, rate and abuse controls, delivery/bounce/complaint status, provider-side idempotency, protected queue payloads/retention, large attachment references and expiring Identity messages. Optional provider-specific adapters/templates and authorized status/admin UI remain separate.


- [x] P2.8: optional Craft.Notifications (provider-neutral requests, channel registration and delivery-time preferences), Craft.Notifications.Jobs (independent transactional jobs per channel; opt-in tenant/user-scoped relational inbox and preferences, additive Catalog migration), and Craft.Notifications.Emails (trusted recipient resolution through existing mail service). No new queue, public send endpoint, or external email by default. Authenticated Catalog inbox and consent regressions.
- [ ] Notification deployment/parity: authorize producers, verified destinations and active membership; configure consent/retention, metrics, per-channel receipts and redacted delivery history, safe text rendering, privacy and abuse controls. Push/SMS/webhook providers, subscriptions/device endpoints, realtime SignalR/Blazor delivery, bulk/admin tools, deduplication-tombstone purge beyond the replay horizon remain separate. No exactly-once guarantee for external providers.

## P3 Blazor

- [x] P3.1: optional presentation-only Craft.Permissions.Blazor, compact snapshot context and PermissionView; native role-only authorization remains independent. Static SSR Catalog TestServer demonstrates isolated native Identity cookie sign-in/sign-out, stamp/account checks, tenant membership, endpoint permissions and antiforgery-protected POSTs. No backend references in the UI adapter.
- [x] P3.2: both Interactive Server and Interactive WebAssembly share a host-neutral component and optional Craft.Blazor bounded same-origin browser HTTP transport. Native cookie-ticket binding, per-request antiforgery and tenant/capability checks, circuit stamp/account/role revalidation, snapshot lifecycle/cancellation, and published Chromium smoke tests. No request-bound evaluator/DbContext in a circuit. Production MFA/OIDC and durable revocation remain explicit host decisions.
- [x] P3.3: semantic-first Blazor components. Keep native markup and role-only apps lightweight; higher-level controls and optional MudBlazor follow the independent primitives foundation.
  - [x] P3.3.1: Craft.Blazor.Primitives common semantic element contracts, opt-in element reference, native arbitrary attributes, child/void distinction, deterministic checked-in element generation with CI drift check; representative elements and native renderer tests. No consumer registration, style, JS or generator.
  - [x] P3.3.2: expand the semantic HTML catalogue in logical groups; preserve exact native tags, accessibility and void semantics. Do not invent markup or styles.
  - [x] P3.3.3: declarative flow primitives If, Unless, ForEach<T>, For (finite integer range with exclusive end and nonzero step), Switch<T> (typed first-match ordered cases and optional default, no mutable child registration), and Fragment. No DOM wrappers; native Razor remains available.
  - [x] P3.3.4: native event, element reference and form binding conventions, accessibility, native framework EditForm/InputBase compatibility; distinguish pure HTML from higher-level forms.
  - [x] P3.3.5: comprehensive rendering equivalence, performance and both Interactive Server/WebAssembly validation.
  - [x] P3.3.6: separate Craft.Blazor.Components accessible state/paging, layout; optional Craft.Blazor.MudBlazor typed query table/cards, QuerySpec filtering/sorting, native validated editor and original-token CRUD. Both hosting modes demonstrated using isolated typed HTTP fixture data; application-owned authorized CRUD screens and deployment validation remain P3.4.
- [x] P3.4: opt-in permission-aware navigation; real Catalog product CRUD, active tenant/account directories and delegated tenant-role administration, scoped file upload/download and self-only notification inbox. Both interactive modes use the same application-owned screens and server-authorized APIs. Published-host browser regression coverage and deployment guidance are included.
  - [ ] Production account and tenant lifecycle: define global authority, invitations, membership provisioning/revocation, password recovery/MFA and administration audit/retention before adding these operations. The P3.4 directory and role assignment are not global account or tenant management.
  - [ ] Production file authorization/quarantine, quotas and larger streaming transfers; notification preference controls and realtime inbox updates when needed.

## Consumer simplicity audit

- [x] Clean consumer quickstart and dependency guard; feature-free Data registration, local mapper registration overload, combined query repository and consistent default-key query controller variants. Keep existing explicit customization paths. See [audit](docs/Consumer-Simplicity-Audit.md).
- [x] P4.1: common source package metadata and explicit prerelease version; local-feed artifact, default-key compatibility guard, full package graph validation, independent package-only Quickstart xUnit/executable and optional analyzer/import/static-asset probe. See [NuGet packaging](docs/NuGet-Packaging.md).
- [ ] Public distribution: confirm package ownership, copyright notice, release version, rendered package docs, advisories, signing and publishing policy; validate deployed and interactive package hosts as needed.
- [x] P4.2: [starter templates](Templates/README.md) and [Craft.Cli](Tools/Craft.Cli/README.md) generate project and module source.
- [x] Follow up on the [Milestone 22 review](docs/Library-Review.md) covering schema upgrades, required lookup cycles, unsaved edits, HTTP errors and showcase CI.
- [ ] P4.3: audit production Identity, membership/bootstrap, migrations and host deployment separately.
- [ ] P4.4: consider source generators for repetitive consumer code without hiding write/query and security policy.
