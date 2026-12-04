# Craft integration TODOs

Accepted direction, 30 October 2026: Craft.Core is independent of EF/ASP.NET. Application outcomes use Result/Result<T>; HTTP successes return typed payloads and HTTP failures use ProblemDetails. Breaking changes are intentional. These tasks belong to future projects, not unfinished Core implementations.

## Craft.Data

- [x] Introduce the EF DbContext/persistence contracts here only where they add value; do not restore IDbContext or EF references in Core.
- [x] Coordinate tenant validation, soft delete and stamps before audit capture; save business changes and finalized audit rows in one database transaction. Integrate the current auditing implementation through an optional adapter and remove competing context save coordinators.
- [x] Define restore/permanent-delete APIs, cascades/orphans, filter composition and bulk-operation policies. Restoring deleted rows must not bypass tenant isolation.
- [x] Define transaction/retry and concurrency contracts; repositories share the context transaction and expose optional deferred saves.
- [x] Reject offsets outside EF's Int32 range rather than truncate. Enforce page-size limits in repositories and on HTTP query requests.
- [ ] Add cursor pagination or snapshot-consistent totals only when needed. QuerySpec pages use separate count and item reads.
- [ ] Validate relational behavior against supported real providers, including generated keys, rollback, cancellation, filtering and tenant isolation.

## Web / ASP.NET integration

- [ ] Map Result<T> success to typed payloads, and failures to ProblemDetails/ValidationProblemDetails; do not recreate ServerResponse envelopes. Choose 200/201/204 at the endpoint according to operation semantics.
- [ ] Define one explicit ErrorKind-to-HTTP policy, including mixed error kinds, field-targeted validation errors and stable application error codes. Do not infer severity from enum ordinal or map every timeout to 408.
- [ ] Handle unexpected exceptions centrally, log diagnostic details with correlation, return safe messages, and preserve cancellation semantics. Do not reintroduce FromException helpers that expose exception messages.
- [ ] Integrate existing Domain exception error information deliberately; avoid duplicating error catalogs or making Core depend on Domain.
- [x] Add typed client support for success/page payloads and ProblemDetails, preserving unknown problem extensions and handling non-JSON/network failures.
- [ ] Add request pagination validation, configured page-size limits and source-generated JSON/OpenAPI coverage for actual endpoint DTOs. No custom pagination converter should be necessary.

## Security / MultiTenant

- [ ] Implement scoped read-only ICurrentUser<TKey>/ICurrentTenant<TKey> for HTTP, jobs and other hosts. Test missing/malformed identities, string/Guid/numeric IDs, and cross-request isolation.
- [ ] Keep JWT/token access, claims/roles/permissions, profile lookup and trusted identity establishment in explicit Security contracts; no SetCurrentUserId on Core's read interface.
- [ ] Separate identity from authorization and tenant activation policy. UI visibility must never substitute for server-side authorization.
- [ ] Establish context before persistence/auditing/job execution; adapt it to IAuditContext without a dependency from Core to Auditing.

## Composition and verification

- [ ] Prefer explicit feature registration. Introduce assembly scanning only for a demonstrated need, with lifetime-conflict and trimming behavior defined; removed DI marker interfaces are not registrations.
- [ ] Add an end-to-end sample showing nullable result success, structured validation, safe HTTP failures, pagination, and atomic soft-delete/audit behavior.
- [x] Enforce Core's dependency boundary and complete line/branch coverage in CI; keep future integrations optional.

## Authentication / Identity split (16 November 2026)

- [ ] Implement a shared durable ITokenRevocationStore; retain revocations through expiration plus skew and fail closed on store outages. In-memory registration is development-only and loses revocations on restart.
- [ ] Implement IRefreshSessionStore in an optional Data.Identity adapter: store only unique token hashes, atomically rotate/consume, reject expired/revoked sessions, revoke families on reuse and preserve absolute family expiry. Add concurrent replay/rollback tests before exposing a refresh endpoint.
- [ ] Move account EF mappings/context contracts into Data.Identity. Review LoginHistory shape and soft-delete relationships; base Craft.Data must not require JWT or Blazor services.
- [ ] Add Blazor integration later using validated framework authentication state and protected cookies/OIDC as appropriate. Never authenticate ReadJwtToken output, pass tokens in URLs, block on AuthenticationStateProvider, or expose GET sign-in/sign-out. Define antiforgery, safe local redirects, circuit revalidation and sign-out semantics.
- [ ] Add explicit external OIDC/provider integration separately. Local JWT issuance in Craft.Authentication is optional and is not an authorization-server implementation.
- [ ] Add trusted-origin token acquisition/forwarding only where needed; never forward an incoming cookie token to arbitrary HTTP destinations.
- [ ] Hosts must apply authorization, login throttling/lockout, MFA policy, callback allowlists, trusted proxy/IP handling and safe error responses. Account DTO attributes alone do not provide these controls.

## Craft.Data rewrite (16 November 2026)

- [x] Shared regular/Identity context pipeline; explicit soft delete/restore/permanent delete; independent named tenant/soft-delete filters; tenant write protection; concurrency and versions; transactional auditing adapter.
- [ ] Move the current tenant persistence feature into Craft.MultiTenant when that project is introduced; retain its fluent registration and Core identity contract. Add trusted tenant resolution and database routing there, not in base Data.
- [ ] Add tenant-aware Identity stores, uniqueness and membership policy to the Identity EF adapter. Global account tables must not be advertised as tenant-isolated identities.
- [ ] Implement the existing refresh-session persistence contract atomically in the Identity EF adapter, including replay/family revocation and concurrent rotation tests. No legacy raw-token entity or refresh endpoint is reinstated.
- [ ] Put provider-specific tuning, connection validation, materialized views and provider health checks in optional provider/hosting integrations. Do not install SQL Server, PostgreSQL, MySQL or Aspire packages in base Craft.Data.
- [ ] Keep deployment migrations, distributed migration coordination and seed orchestration in hosting/deployment tooling. Prefer EF native seeding/factories over competing Craft abstractions.
- [x] Keep query specifications in Craft.QuerySpec and EF execution in Craft.Repositories.
- [ ] Define tenant predicates, audit behavior and soft-delete semantics before introducing bulk APIs.
- [ ] Add outbox/domain-event delivery separately: callbacks in the save pipeline must never publish externally before commit.
- [ ] Add provider execution-strategy helpers only with fresh-context replay and application idempotency/ambiguous-commit contracts. Context pooling requires a separately designed resettable tenant/feature lifetime model and is currently unsupported.

- [ ] PostgreSQL release gate: Npgsql.EntityFrameworkCore.PostgreSQL 11.0.0-rc.3 pins EF 11.0.0-rc.3.26522.148. Once a stable EF 11-compatible provider is released, add it to provider tests and run the same suite against a disposable PostgreSQL database before claiming support. Do not suppress dependency-version warnings or downgrade production EF.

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
- [ ] Add reusable Result<T>/Domain-exception HTTP translation to a future shared ASP.NET integration (usable by MVC and minimal APIs); keep Core independent. Provider-specific constraint classification belongs in optional persistence/provider adapters, never raw-message parsing or provider packages in controllers.
- [ ] Move V10 API versioning, rate limiting, request-body limits, antiforgery, CORS ETag exposure, authentication policies and OpenAPI setup into optional hosting/web integrations. Configure framework services directly; do not restore reflection-based registration.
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
- [ ] Endpoint contract required: streaming needs actual upload/download routes, authorization, limits and partial-transfer semantics; the current API exposes bounded JSON only.
- [ ] Host integration required: authentication/antiforgery handlers need the selected browser/server identity and token flow, trusted origins and circuit/request ownership. Do not guess credentials or singleton token storage.
- [ ] Shared server schema required: application error-code translation needs agreed Result-to-ProblemDetails fields; unknown extensions are preserved today.
- [ ] Application publish validation required: Native AOT needs complete DTO metadata and AOT-compatible mapping, verified in a consuming application. JsonOptions already accepts a generated resolver; this is not a claim of end-to-end AOT support.
