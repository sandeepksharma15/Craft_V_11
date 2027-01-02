# Copilot Memory

> **Purpose:** Persistent cross-session knowledge base. The AI reads this file at session start and appends learnings during work.
> **Rule:** Only add entries that would save time or prevent mistakes in future sessions. Keep entries concise (1–2 lines each).

---

## Corrections

<!-- User corrections to AI behavior or output. Format: `- YYYY-MM-DD: <what was wrong> → <what is correct>` -->

## Preferences

<!-- Explicit user preferences for code style, tooling, or workflow beyond what .editorconfig covers. -->
- 2026-09-09: Prefer the newer C# extension member syntax (`extension<T>(...)`) for extension methods when supported by the language and applicable to the target type.
- 2026-09-11: In test projects, prefer reusing existing shared fixture classes (for example `TestExpressionModels`) over creating new private test classes; keep nomenclature consistent across projects.

## Architecture Decisions

<!-- Non-obvious technical decisions made during development. Include brief rationale. -->
- 2026-09-08: Collection-related extensions are split by target type (`ICollection<T>`, `IEnumerable<T>`, membership-on-item) and queryable extensions live in the LINQ area to keep files cohesive and discoverable.
- 2026-09-29: Keep reusable test models and EF Core fixtures in `Tests/Support/Craft.Testing`; keep fixtures requiring a Craft library with that library's test project.
- 2026-09-29: Group reflection test shapes under `Craft.Testing.Reflection.ReflectionTestModels` so multiple test suites can reuse inheritance, nested properties, clone graphs, and private-constructor cases.
- 2026-09-29: Expression extension APIs remain in Craft.Expressions but use `System.Linq.Expressions` to be available with the natural BCL namespace; keep the package's auto-using list aligned.

- 2026-09-30: Utilities helpers retain `Craft.Utilities.Helpers` while source/tests are grouped into Timing, IO, Text and Resilience folders; use injectable `TimeProvider` and fake time for scheduling tests.

- 2026-10-06: Define the source-wide default key type through CraftDefaultKeyType in root Directory.Build.props (System.Int64 by default); use its generated KeyType alias instead of per-project aliases. Generic key contracts remain independent.

- 2026-10-07: Domain transfer bases are mutable classes with reference equality. Entity equality requires an assigned ID and the same runtime type; configure key generation in persistence rather than a generic Identity annotation.

- 2026-10-07: DomainEventBase requires UTC timestamps and supports restoring a non-empty event ID; event equality remains ID-only. Concrete JSON event constructors must forward persisted metadata rather than regenerate it.

- 2026-10-07: Craft exceptions are grouped under Craft.Domain.Exceptions subnamespaces; named types have fixed statuses and immutable error snapshots. ToErrorInfo hides server diagnostics by default; FromException preserves cancellation and never infers client fault from runtime argument errors.

## Patterns & Conventions

<!-- Recurring patterns discovered in the codebase that new code should follow. -->

## Gotchas

<!-- Pitfalls, quirks, or non-obvious behaviors encountered in this workspace. -->

- 2026-09-30: Reflection property value APIs support case-sensitive dotted paths with public-only access by default and explicit non-public opt-in; use strict assignment and write back nested structs. Setters require reference-type roots and reject init-only properties.

- 2026-09-30: Generate simple DOCX/PDF test inputs during Arrange with Craft.Testing.Documents.TestDocumentFactory and isolated disposable Craft.Testing.IO.TemporaryDirectory; avoid copy-to-output binary fixtures for Live Testing portability.

- 2026-10-07: All runnable test projects use native Microsoft Testing Platform via global.json, xunit.v3 and coverlet.MTP; avoid VSTest packages and legacy TestingPlatformDotnetTestSupport. Coverage reports have timestamped filenames.

- 2026-10-07: DomainExtensions lives with its contracts in Craft.Domain.Abstractions. Null/default IDs never match tenant/user associations; IsNullOrDefault uses IHasId and exact default-key semantics (negative IDs are assigned). Parsing and creator-audit aliases do not belong in these extensions.

- 2026-10-28: EntityHelper only inspects entity/tenant type contracts. Use entity Equals and existing identifier APIs instead of competing equality/default-ID helpers. Key lookup supports open generics and rejects ambiguous IEntity<TKey> contracts; TryGetEntityKeyType returns false/null for missing or ambiguous contracts.

- 2026-10-28: Reusable type-contract reflection lives in Craft.Extensions TypeExtensions: HasImplementedInterface supports open generic interface definitions; IsGenericTypeOf matches only the type itself. EntityHelper delegates these checks and retains domain key selection/ambiguity rules.

- DomainResources is a manually maintained validation facade over the sole English .resx catalog. Use resource-backed DataAnnotations, ambient UI/format cultures or explicit-culture Format; no global Culture override, duplicate constants/Localized wrappers, or unused exception catalog. DomainConstants.Fv adapts resource templates to FluentValidation tokens.

- DomainConstants regexes use \A/\z whole-input anchors and support NonBacktracking. Preserve documented ASCII/code and unsigned numeric policies; phone permits Unicode digits but only literal spaces. Email/URL/phone are basic format checks, not complete semantic validators; DataAnnotations still needs Required for empty values.

- Craft.CryptKey uses an explicitly configured singleton IHashKeys and a typed Hashids payload for int/long/Guid; no implicit encoder/salt or service-locator extensions. Configuration is validated/snapshotted; strict decoding throws FormatException and Try decoding rejects invalid input. Tokens are obfuscation, not authorization or authenticated encryption.

- Craft.Auditing is opt-in and observational. AuditedDbContext coordinates business and audit writes in one relational transaction/savepoint; failed saves/outer rollbacks require a fresh context. The planned Craft.Data context pipeline owns ISoftDelete changes before audit capture (superseding repository ownership). Use IAuditContext, scoped option snapshots, exact composite-key lookup, and explicit scheduled ArchiveDueAsync batches; no static configuration or automatic graph scanning.

- V10 architecture inventory and proposed V11 boundaries are recorded in docs/Craft-V10-Architecture-Review.md. Treat proposals as recommendations until accepted; do not automatically port V10 dependencies or provider stubs.

- Craft.Core has no package/framework/project dependencies beyond .NET. Result/Result<T> carry immutable structured errors without HTTP status; nullable success remains success. Page<T>/PageInfo use standard JSON and checked long pagination. Current identity contracts are read-only with TryGetId; deferred Data/Web/Security work is in root TODO.md. Removed EF/HTTP/envelope/DI-marker APIs must not be reintroduced into Core.

- Craft.Security is replaced by Craft.Authentication (optional local JWT issuance/validation/revocation and HTTP current user) and Craft.Identity (account models/refresh-session contracts). No raw cookie JWT authentication or implicit production in-memory revocation. Blazor and transactional Data.Identity integration are deferred in TODO.md; refresh secrets are never persisted, only hashes.

- Craft.Data owns the one relational save coordinator; Craft.Auditing plugs into it with a one-way Data dependency. CraftIdentityDbContext shares that coordinator. Features are explicit, contexts scoped/unpooled, tenant identities snapshotted and query-parameterized, and failed writes require fresh contexts. ISoftDelete remains a Domain contract; behavior lives in Data.

- Craft.Repositories defaults to autoSave=true by user preference; false stages a shared unit. Every save commits the entire context. Read interfaces materialize/no-track; tracked editing preserves originals. includeDetails applies overridden default includes, never graph discovery. Core EF behavior stays in Craft.Data; test stubs are separate and fail for unconfigured operations.

- Tenant IDs participating in EF keys use context-based client value generation before tracking, so nullable/default keys work in tenant-safe relationship graphs. Non-key tenant values still use the save pipeline; explicit cross-tenant ownership remains rejected.

- Craft.Controllers: authenticated abstract DTO-based read/CRUD/soft-delete bases; original ETag required for IHasConcurrency updates/deletes/restores (428 missing, 400 malformed/wildcard/list, 412 stale/race). Batch tokens are per-item. Explicit mapping; one shared-context save; query-level visibility for collections. Host owns antiforgery, body limits and policies.

- Craft.HttpServices composes Core Result/Result<T> with HTTP metadata; controllers still return typed payloads/ProblemDetails. Caller cancellation propagates; transport failures are sanitized outcomes. No implicit write retry or ETag refresh. Inject MapsterMapper.IMapper with host-owned TypeAdapterConfig in clients/controllers; tracked updates remain explicit allowlisted mappings, and entity repositories have no mapper dependency.

- 2026-12-04: Prefer interface-based injected services and meaningful class folders throughout the solution. HttpServices keeps its public Craft.HttpServices namespace while grouping Abstractions/Services/Models/Options; default-key interfaces inherit their default-key parent contracts.

- 2026-12-04: User authorizes committing and pushing completed work, creating/updating its PR, and merging it into master after applicable validation, after every completed feature/task without asking again. Publish all pending task changes, reconcile remote updates first, and distinguish GitHub publication from syncing the user's Windows checkout.

- 2026-12-04: Keep master current with completed features; verify historical squash-merged branch tips before declaring them safe to delete. Branch deletion remains the user's action unless explicitly requested.

- 2026-12-04: QuerySpec client builders produce QueryRequest snapshots; typed selectors emit exact case-sensitive member paths, string aliases remain supported. Search preserves V10 OR-within/AND-between groups. LIKE/NOT LIKE are explicitly policy-allowed, parameterized and translated to EF in QueryRepository; no EF dependency or executable-expression transport in QuerySpec.

- 2026-12-22: P0 keeps EF query extensions in optional Craft.Data.Extensions and document conversion/extraction in Craft.Documents (existing public namespaces); do not reintroduce these dependencies in Core/Domain/Utilities. Existing utility coverage collects both assemblies.
- 2026-12-22: The reference catalog uses in-process TestServer, SQLite EF migrations and the real HTTP client/controller/repository pipeline; demo authentication must never be used in a listening host. Extend this sample when adding features.

- 2026-12-22: Craft.AspNetCore owns Result/Domain ProblemDetails for MVC/minimal API (errorCodes, field errors, generic 5xx, traceId/no-store); Controllers registers an EF-specific 412 mapper, no EF dependency in the shared host package. Native host policies remain explicit.

- 2026-12-22: P1.2 moves TenantFeature/UseMultiTenancy to optional Craft.MultiTenant while retaining Craft.Data namespace; only marker/guard and persistence coordinator remain in Data. HTTP candidates are not authorization: active directory + explicit membership policy establish one immutable scope before persistence. Tenant endpoints require named policy and middleware; database routing requires an established key, no fallback. Use numeric/Guid keys or verify string collation; no global dependents referencing tenant principals.

- 2026-12-22: P1.3 optional Craft.IdentityEF.Security uses a global factory-backed Identity context (not tenant-routed), globally unique accounts, tenant membership with activation/expiry, hashed refresh entries and a serialized family row. JWT validation checks family/stamp and token revocation; only fully verified sign-in may start sessions. Keep base IdentityEF free from JWT/tenancy. Retain family history until expiry; do not automatically retry refresh.
- 2026-12-22: Patch Microsoft .NET 11 packages/runtime to 11.0.1 and use SDK 11.0.101 or later supported patch; direct Microsoft.Bcl.Cryptography 11.0.1 resolves prior transitive advisory. Do not suppress NuGet audit warnings.

- 2026-12-23: Craft.Configuration is optional native required-section binding, strict validation/startup and reload; no V10 secret-wrapper/cloud-provider stubs. Craft.Cache uses one native backend with explicit global/tenant/user/combined scopes from read-only Core identity contracts; SHA-256 typed/partitioned keys, absolute TTL and exact invalidation. No automatic caching, wildcard erase, authorization cache or hidden local distributed layer.

- 2026-12-23: Craft.Files uses private, provider-neutral stream contracts and explicit named extension/byte policies. One global or trusted Core tenant scope and provider per host; generated opaque IDs and typed tenant hashes, no public physical paths or ID-as-authorization. Local same-partition staging/rename publishes complete content and SHA-256 metadata, with ordinary failure cleanup; deployment ACLs, scanner/quarantine, per-resource authorization, quotas and crash/DB consistency remain host-owned. No Blazor, EF, cloud SDK or process-local file token dependency.

- 2026-12-23: Craft.Logging is optional host-owned Serilog configuration, no new ILogger abstraction/static logger mutation or default sinks; Craft.AspNetCore owns opt-in provider-neutral metadata-only request completion logging. Preserve server TraceIdentifier for ProblemDetails/response/scope; ignore incoming custom correlation headers, keep native W3C Activity separate, never buffer/log payloads, raw paths/queries/headers/identity or exception messages. Sink access, retention, deployment and other log sources remain host-owned; auditing remains independent.


- 2026-12-23: Craft.Outbox is optional Data/Core integration: explicit IDomainEvent JSON snapshots staged in the existing save unit, unique EventId and stable versioned name. Tenant partition uses the trusted scoped key and verifies it against the context's typed tenant feature; global outbox cannot attach to a tenant context. Separate committed workers claim with conditional EF bulk updates, expiring token fencing and bounded attempts/backoff; dead-letter/requeue/retention are scoped. No broker/scheduler/implicit event scanning or exactly-once; destination idempotency and tenant-authorized polling remain host-owned.

- 2026-12-23: Craft.Jobs is optional Outbox/MultiTenant integration. Register stable typed job names instead of a separate dispatcher (optional non-job fallback); Schedule stages without committing, with UTC eligibility and stable ID. Native/manual polling owns fresh worker scopes; tenant mode takes a bounded trusted source and verifies active directory identity/key again in a fresh handler scope. Existing claims/retries/dead letters/retention apply; no additional schema, user impersonation, cron engine, pending cancellation, Hangfire or destination inbox.

- 2026-12-23: Craft.Emails is optional Core/MailKit immediate delivery, no persistence/web/Jobs dependency; scoped provider, validated host-owned SMTP sender and required TLS, stable delivery IDs, sanitized Core results, bounded MIME and application-coded templates. Craft.Emails.Jobs stages typed email snapshots through the existing Jobs/Outbox and trusted tenant worker; no independent queue/table/priority/status or exactly-once. Treat queued payloads as sensitive; external provider acceptance/idempotency and authorization remain host-owned.

- 2026-12-23: Craft.Notifications is provider-neutral; optional Jobs bridge stages one stable ID per requested channel, no provider call or hidden commit. In-app and preference storage is opt-in with tenant scope matched to the context, authenticated self-only inbox/preferences and retained dismissal tombstones. Evaluate effective category/default preferences at execution (missing = InApp only), no urgent bypass. Email adapter resolves a trusted verified recipient at delivery and invokes Craft.Emails directly, not a second job. External acceptance/idempotency, destination authorization, retention and additional transports/admin/realtime remain host-owned.

- 2026-12-23: Craft.Permissions is independent of EF/web; optional IdentityEF adapter stores normalized catalog/role/grant/assignment records in the global security context and rotates tracked membership epochs. Application roles are immutable runtime and catalog synchronization requires an explicit versioned review plan; tenant roles are copied, scoped and delegated only within actor authority. Use native ASP.NET endpoint policies for role-only or capability gates and app-owned predicates for object visibility. Compact versioned Base64url bitmap is a UI hint only, not a claim or authorization proof. No automatic auth cache or Blazor integration.


- 2026-12-23: Permissions consumer simplicity: shared Craft.AspNetCore CRUD operation metadata is policy-neutral; optional RequireCrudPermissions MVC convention maps explicit generated codes to every inherited route (query POST is Read, restore defaults to Update) with configurable Read prerequisite and separate restore capability. Fail MVC discovery for unmapped/anonymous actions; custom actions require explicit permission/role. Keep controllers independent of Permissions and preserve native/contextual authorization. Within one authorization evaluation, same declared scope requirements share fresh authoritative access; no cross-request cache. Standard generic CraftUser/CraftRole use shorter key-only registration overloads.

- 2026-12-23: P3.1 optional Craft.Permissions.Blazor consumes explicit cascading display context (catalog, expected scope, snapshot); no auth provider, cache, backend/host dependency or server authorization. Native role-only uses framework components. Catalog static SSR test routes isolate Identity cookies from API bearer/demo scheme, use local POST forms with native antiforgery, per-request stamp/account and tenant membership checks. No interactive request-service reuse, default credentials, public demo host or production session/MFA claim.

- 2026-12-23: P3.2 uses a single interactive component for native Server and WebAssembly. Browser transport is optional Craft.Blazor, HTTPS/same origin/bounded JSON, no server credentials forwarded; API binds the active cookie ticket to the component and verifies native antiforgery on every write. Request-bound tenant/permission authority remains on the API. Native circuit revalidates account/stamp/roles/expiry; display snapshots clear on explicit refresh/rejection, may retain last verified state during periodic revalidation, and obsolete results are fenced. Published loopback smoke host disables demo auth, uses ephemeral test keys/password and is not production. Durable revocation, MFA/OIDC and production configuration remain host-owned.

- 2026-12-23: P3.3 adopts semantic-first Craft.Blazor.Primitives (only Microsoft.AspNetCore.Components.Web; no dependency on browser transport, permissions, host, EF or UI vendor). PascalCase native tag names, a single corresponding element without extra markup/style, native unmatched attributes and opt-in DOM reference; container vs void contracts. Explicit catalogue generates checked-in C# with CI drift verification; no consumer generator or service registration. Add For and typed first-match Switch alongside If, Unless, ForEach and Fragment in the later flow milestone; no mutable child registration or mandatory replacement of native Razor. Keep layout, form abstractions and MudBlazor separate.

- 2026-12-23: Semantic HTML catalogue covers app content; leave executable, obsolete, document metadata, template/slot and non-HTML namespaces native. Flow: For uses int exclusive end and widened counter, rejects zero step; ForEach enumerates once in a single sibling key scope; Switch uses ordered typed cases, first match and keyed branch with no DOM wrapper, no registration. Native @onclick/@oninput via splatting; HTML directive modifiers on components can conflict, use explicit PreventDefault/StopPropagation event-name parameters. Typed forms use native EditForm/InputBase, not invented bind semantics on raw tags. Browser smoke validates both actual render modes; native markup equivalence and observational timing over 500 table rows, no flaky timing gate.

- 2026-12-24: P3.4 optional PermissionNavLink/AnyOf are presentation only; role-only remains native. Catalog owns actual screens and DTOs, reuses server-authorized typed CRUD and delegated roles, shows active tenant/account directories and self-only inbox. Browser session/antiforgery boundary covers MVC and minimal APIs. Bounded binary file transfer stays browser-to-server; do not increase JSON/circuit limits. Global identity/tenant lifecycle and production file policies remain host-owned.

- 2026-12-24: Consumer simplicity audit: keep Craft.Quickstart independent of optional security/infrastructure/vendor UI; its TestServer role header and EnsureCreated are demo-only. Feature-free AddCraftDbContext overloads omit empty callbacks; AddCraftControllers(mapping => ...) registers host-local config + scoped mapper and rejects preexisting registrations. IQueryRepository combines existing interfaces on the same scoped instance; default-key query controllers match other bases; split custom paths remain. Use explicit DTO/write/query policy and native auth. Source-emitting templates/packaging/deployment are follow-up, not hidden runtime configuration.

- 2026-12-24: P4.1 source-only package metadata is centralized in Source/Directory.Build.props/targets; same-version local prerelease packages use compiled Int64 default keys, reject alternate-key pack; generic contracts and source key overrides remain. Verify complete nuspec/asset graph plus package-only external Quickstart and optional analyzer/import/static-asset probe with isolated cache/source mapping. No public publish, umbrella package, signing or release credentials; copyright placeholders must be resolved before distribution.
- The Identity and Aspire templates keep the SDK Individual Accounts schema. Craft.Permissions defines capabilities and code-owned roles. The latest scoped AccessHistory record supplies the current assignment and must be retained. Only trusted operators provision administrators or enroll tenant members. Tenant mode uses one configured scope per host with global identities. The Aspire UI signs short-lived catalog tokens and only the API verification key crosses into the API.
- Craft.Blazor.Application owns the shared workspace, navigation, layout, actions, notification sources and CRUD infrastructure. Templates/pack.py copies only the showcase work-order module and applicable demo files. Keep grid paging in the authenticated database provider and limit recent order links to 25. Anonymous apps and the gallery use DemoWorkspace only. Identity and Aspire enforce workspace.use and workspace.configure in the UI host with per-operation service scopes, account-owned work orders and notifications, and deployment-scoped settings. Keep data checks independent of menu visibility.
- Craft.Blazor.Application generates fields only for explicit Display(AutoGenerateField = true) properties on draft DTOs. DraftKey opts into tab-scoped protected storage for the whole DTO. Use EditorChange for successful editor mutations. Scope browser views and draft keys to the trusted account and tenant. Work-order batch completion requires an exact match on all selected revisions before committing the inbox update.
- Craft.Cli is built in the solution and packaged separately with the starter kit. Templates/verify_modules.py compares the generated Product preview with Samples/Craft.CSS.Showcase/Modules/Product. Regenerate both when changing the emitter. Authenticated module APIs and migrations live in the UI host so they share account and tenant enforcement. Never expose the circuit-only demo as an anonymous write API.
- Craft.Cli related modules use --inventory or --schema. Keep the generated Inventory and Product showcase folders including .craft-files in sync with the emitter. Related data uses scoped SQLite queries and composite links in Identity and Aspire. Preserve revision checks, server-side rules, protected writes and the separate demo implementation.
- Milestone 23 adds normalized craft-schema-v1 metadata to generated manifests. Use the CLI for compatible regeneration only. Keep mandatory lookup dependencies acyclic, use WorkspaceEditGuard for transient dictionary editors and preserve ProblemDetails code and field errors. The showcase workflow runs all verify-craft scripts with axe-core in Chromium.
- Milestone 24 related modules use bounded pages, database stock aggregates and opt-in warehouse grants. Keep the original Create and UpgradeV2 migrations immutable. Adding new versions needs explicit upgrade tests. Run Templates/verify.py with CRAFT_INVENTORY_BENCHMARK for disposable Identity load measurements. Keep the preview circuit-local.
- Milestone 25 adds Activity history through an additive V3 migration. Preserve earlier migrations and document format 2. Regenerate the showcase after CLI changes. Verify all kit checksums and use an empty output directory. Review visual changes against the full rendering artifacts.
- Milestone 26 shares Samples/Craft.CSS.Showcase/Portal and craft-docs assets through Templates/pack.py. Keep generated app documentation development-only. Test copied examples with verify-craft-portal.py and all five hosts with Templates/verify.py.
- Milestone 27 adds craft-enterprise. Templates/enterprise.py layers it onto Aspire and invokes the same CLI consumers install. Generated records belong to the API, with account, tenant and module isolation. Keep the five other starters compatible. Verify all six with Templates/verify.py and test both live relational providers in package CI.
- Milestone 28 Enterprise generates typed modules from annotated Domain models with --entity and one optional --detail. Keep the owner and parent predicates, composite foreign key, revision checks and migration immutability. Store the cross-project manifest under UI/Modules. Verify the PurchaseOrder example on all three providers and in the browser with Templates/verify.py.
- Phase A checks Enterprise migration readiness and preserves uncertain writes in the editor. Keep WriteResult, generator templates and RecordPage.FromWindow aligned. Enterprise defaults to manual account closure review. IPagedInboxStore supplies the local read cursor and total unread count. Test compatibility with unpaged hosts and late arrivals.
- Phase B uses Craft.Idempotency for Enterprise POST only. Preserve protected RequestKey across draft recovery, authorize every retry and re-read the current scoped record. Migrate receipts before rollout. Keep typed and standard generators, provider tests and Templates/verify_enterprise.py aligned.
- Phase C keeps ApplicationText and WorkspaceDefaults scoped. Preserve null language inheritance on settings and appearance. Update WorkspaceLanguages, generated Page.tpl and Templates/verify_shell.py together when changing this contract.
- Phase D keeps Craft.FeatureManagement host-independent. Workspace overrides only narrow trusted deployment policy. Recheck current limits inside work-order transactions and retain the latest FeatureHistory revision per scope and code. Test stale confirmations in Templates/verify_shell.py.
- Phase E shares Craft.Reporting writers with the grid adapter. Preserve literal grid text, reauthorize every account report download and keep scheduled report payloads limited to subscription IDs. Verify with capture mail and generated starters.
- Phase F keeps Craft.Workflow independent. Persist one decision per revision, resolve permissions and escalation recipients server-side, and treat the shared ApprovalDemo as a simulation. Test stale deadlines and duplicate revisions with the SQLite worker.
- Phase G preserves Craft.Documents extraction. Keep version rules in Craft.Documents.Management and EF plus Craft.Files in Craft.Documents.Storage. Bind every approval to a specific version, and retry tombstoned purges in the original file partition.
- Phase H keeps Craft.Search provider-neutral. Preserve ordinal scope and grant checks, current object authorization, monotonic revisions and deletion tombstones. Run the PostgreSQL 17 pg_trgm contract with CRAFT_SEARCH_POSTGRESQL against a disposable database.
- Phase I keeps pgvector opt-in. Apply the updated lexical schema first. Count facets after authorization, never persist embeddings in saved queries, and deduplicate alert notification attempts by owner, saved ID and version.
- Phase J uses Microsoft.Extensions.AI contracts. Keep the starter assistant offline by default, authorize hosted processing explicitly and recheck exact source revisions. Verify adapters with captured HTTP and private document fixtures, never live credentials in CI.
- FieldDesk uses static server-rendered Blazor. Seed only an empty development database via standard input. Keep Identity tracking separate from the fresh receipt writer and run verify-fielddesk.py against a disposable publish.
