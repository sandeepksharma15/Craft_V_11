# Craft V11 production readiness after Phase J

This historical baseline predates [Phase K implementation and release checks](Readiness.md#phase-k-release-checks).

**Continue previews and controlled pilots. Hold the general stable release.** The most useful next milestone is reliability work on existing features. Start with workflow isolation and persistence, then resolve the PDF dependency before shipping stable packages. Neither issue requires redesigning Craft.CSS or delaying teams that only consume the UI.

[Package inventory](Package-Inventory.md) · [Deployment checklist](Readiness.md) · [Historical review](Library-Review.md)

## What can ship where

| Scenario | Decision | What the adopter must verify |
|---|---|---|
| Native CSS, Blazor controls and application shell | Suitable for a pilot | Validate token overrides, keyboard focus, screen readers, contrast and interactive rendering in the target app. |
| Dashboard, Portal and Focus | Layout examples | Circuit data is temporary. Choose persistent storage and enforce permissions on the server before storing business data. |
| Identity and Aspire | Starting points for a persistent app | Apply account migrations, persist protection keys, test recovery and provision production secrets. Aspire adds a catalog API. The UI still owns workspace data. |
| Enterprise | Pilot after a deployment rehearsal | Test UI accounts and the separate records API together. Rehearse migrations, restore, account removal, access revocation and uncertain writes against the chosen database. |
| Workflow, private documents and delivery workers | Gate each integration | Pass the scope, timestamp, storage recovery and duplicate delivery checks below. |
| Hybrid search and assistants | Opt in per host | Validate access, capacity, language behavior, model routing, spend limits and failure handling with the deployed providers. |

## Findings and acceptance tests

### 1. Filter workflow history by scope before resolving policy

**High priority for shared databases.** [WorkflowStore.LoadAsync](../Source/Infrastructure/Craft.Workflow.Jobs/WorkflowStore.cs#L19-L34) calls an ID-only lookup, materializes the history and resolves the definition before checking scope. A PostgreSQL probe requesting another scope's ID returned null as expected, but the directory ran once. No cross-scope record was returned. An unavailable historical definition can still make an unrelated lookup fail.

Apply scope and ID in the user-facing query and retain the ordinal scope check after materialization. Keep the trusted deadline worker path explicit. Verify the resolved definition matches the stored name and version. Test missing and foreign IDs with a directory that throws if called. Both should return null with zero directory calls. Verify correct-scope replay and deadline escalation separately.

### 2. Make workflow concurrency checks independent of timestamp precision

**High priority before PostgreSQL workflow adoption.** [StageAsync](../Source/Infrastructure/Craft.Workflow.Jobs/WorkflowStore.cs#L36-L45) compares the entire previous entry with the persisted record. A single writer can receive a concurrency error after a database round trip.

1. Start a workflow at `DateTimeOffset.UnixEpoch.AddYears(50).AddTicks(7)`. Persist the initial entry through EF Core on PostgreSQL 17.
2. Reload without changing the row. The stored timestamp lost seven .NET ticks at microsecond precision.
3. Decide using the original instance and stage the next revision. The comparison threw `DbUpdateConcurrencyException` before notification or scheduling. The probe isolated the EF comparison inside a rolled-back transaction.

Follow the [reload pattern](../Source/Infrastructure/Craft.Workflow.Jobs/README.md) for every command today. Define a canonical persisted representation for timestamps including deadlines, or use a store-issued concurrency token with validated history. Preserve the unique revision constraint. Require a round-trip test with sub-microsecond values, rejection of altered history and a two-writer race where exactly one transaction commits.

### 3. Resolve the PDF dependency before stable publication

**Stable release gate.** Packing [Craft.Reporting](../Source/Infrastructure/Craft.Reporting/Craft.Reporting.csproj) and [Craft.Documents](../Source/Infrastructure/Craft.Documents/Craft.Documents.csproj) locally with `PackageVersion=11.0.0` produced NU5104 for `PdfPig 0.1.17-alpha-202610280031-86fd0` in both. This was a metadata trial using existing Release builds. No packages were published. Reporting brings this dependency into starter apps even when they only use other formats.

Validate a stable dependency against the PDF fixtures or isolate the dependency in an opt-in preview adapter. Run a clean stable pack with NU5104 treated as an error, restore generated consumers from that feed, check dependency advisories and verify rendered package metadata, provenance and signing before publication.

### 4. Budget AI context after serialization

**High priority for multilingual document assistants.** A [preview](../Source/Infrastructure/Craft.Documents.Management/DocumentPreview.cs) allows 4,096 characters. [DocumentAssistant](../Source/Infrastructure/Craft.AI.Documents/DocumentAssistant.cs) forwards an authorized, complete preview to [GroundAsync](../Source/Infrastructure/Craft.AI/AiSession.cs#L88-L104). Calling that method with one source containing 4,096 repetitions of `界` failed before provider execution. The JSON string alone measured 24,578 characters against the [24,000 default](../Source/Infrastructure/Craft.AI/AiUsage.cs), before the title, question or instructions.

Preflight the full serialized request. Offer an explicit smaller-excerpt action when it exceeds the budget. Preserve citations, avoid silent truncation and never charge rejected input. Cover ASCII, CJK, Arabic, emoji, long titles and multiple sources at the boundary. Keep input character limits separate from model token and cost limits.

[MemoryAiLedger](../Source/Infrastructure/Craft.AI/AiUsage.cs) keeps per-day entries in one process without expiry. Use atomic reservations across replicas and a retention policy for production. [OpenAiProvider](../Source/Infrastructure/Craft.AI.OpenAI/OpenAiProvider.cs) derives hosted status from the endpoint. A loopback proxy can forward data externally. Classify the final destination explicitly and test hosted permission denial before sending content.

### 5. Reconcile file storage and database state

[DocumentStore](../Source/Infrastructure/Craft.Documents.Storage/DocumentStore.cs#L36-L67) uploads before saving metadata and attempts cleanup on database update errors. An interruption between stores can leave a private object without a row. The [file contract](../Source/Infrastructure/Craft.Files/Abstractions/IFileService.cs) lacks a general object inventory. A host needs provider inventory or a durable upload journal.

Exercise process interruption after upload, uncertain commit, failed deletion and a retry during a legal hold. Compare tenant-scoped keys with committed versions after a grace period. Quarantine ambiguous objects, retain audit evidence and prove that a slow upload or held version survives reconciliation.

### 6. Treat remote delivery and client retries separately

[Outbox dispatch](../Source/Data/Craft.Outbox/Services/OutboxDispatcher.cs) publishes before acknowledgement. A crash after remote success can redeliver a message. Use stable delivery IDs, destination deduplication and observable retry and dead-letter handling. Rebuild the recipient's current access on each [search alert](../Source/Infrastructure/Craft.Search.Jobs/SearchAlertJob.cs) or [report delivery](../Source/Infrastructure/Craft.Reporting.Jobs/ReportDeliveryJob.cs) attempt. Test revocation between attempts and document residual duplicate risk for channels such as SMTP.

[Enterprise create receipts](../Templates/Enterprise/README.md#upgrade-from-milestone-28) protect matching keyed POSTs within retention. A lost update or delete response still requires rereading current state. Test concurrent replay, different payloads under the same key, expired receipts and revoked grants. Keep generic HTTP retries disabled for writes without a replay contract.

### 7. Define search behavior and measure the cost of authorization

With two readable records titled “Travel rules” and body “expenses”, both providers returned two for `travel rules`. For each of `travel OR accounting` and `travel -refund`, [memory](../Source/Infrastructure/Craft.Search/MemorySearchIndex.cs) returned zero and [PostgreSQL](../Source/Infrastructure/Craft.Search.PostgreSQL/PostgreSqlSearchIndex.cs) returned two. This is a provider syntax difference. Show only supported operators in help, and record provider and language assumptions for saved searches.

[Expansion](../Source/Infrastructure/Craft.Search.Advanced/SearchDictionary.cs) permits eight lexical variants. [Hybrid ranking](../Source/Infrastructure/Craft.Search.Advanced/AdvancedSearch.cs) can add a vector query. With up to 256 candidates per query, restrictive access can make sequential authorization expensive and leave pages short. Facets describe ranked candidates. Measure callback counts, recall, database plans and tail latency with sparse grants and large tenants before changing exact cosine ranking. Batch authorization only if scope and record-level checks remain equivalent.

The [showcase](../Samples/Craft.CSS.Showcase/Shell/WorkspaceSearch.razor#L154-L175) rebuilds an in-memory index from up to 100 recent orders. Keep demo embeddings local. For hosted embeddings index changes in a worker, track revisions and deletions, and measure reindex cost and lag.

## Architecture and developer experience

**Keep the package boundaries for now. Simplify the first install.** All 64 packed direct Craft dependency sets matched the source project references. The [inventory](Package-Inventory.md) covers six Core, eight Data, 27 Infrastructure, seven Security, 12 UI and four Web packages. Dependency counts alone do not establish whether an assembly is redundant.

| Area | Recommendation | Reason |
|---|---|---|
| Core, Data and Web | Keep the foundation independent and add a short guide for choosing repository, HTTP or API integration. | Craft.Core has 12 direct package consumers. Moving hosting dependencies there would affect unrelated adopters. |
| Security | Keep permission contracts separate from host and Identity EF adapters. | Craft.Permissions.IdentityEF brings 11 other Craft packages. Applications with their own identity store can avoid that dependency tree. |
| UI | Preserve native CSS, unstyled components, styled controls and the application shell as separate entry points. | Craft.CSS has no Craft dependencies. Craft.Blazor.CSS adds four other packages, with HTTP and export optional. |
| Infrastructure | Retain separate providers and worker adapters. Consider extracting workflow persistence only when a host needs history without scheduling. | Craft.Workflow.Jobs brings 11 others including notification and job infrastructure. Craft.Search.Jobs brings ten. Merging workers into contracts would spread those dependencies. |
| Templates | Add a minimal profile alongside the complete examples. Generate optional features with their routes, registrations, assets and tests together. | The [layout project](../Templates/App/CraftStarter.csproj.in) declares 11 Craft packages and resolves 20 including dependencies. The [accounts project](../Templates/Accounts/CraftStarter.csproj.in) declares 12 and resolves 23. These counts exclude additional service projects. |

Publish a task-based package chooser and one example per integration showing required registrations, lifetime, authorization, migrations, cancellation and error handling. Standardize how callers distinguish invalid input, denied access, missing resources, conflicts and transient failures. Today file operations return results, workflow conflicts use EF exceptions and AI limits use exceptions. Map these deliberately at the host boundary before considering breaking API changes.

### Data and deployment checks

* [QueryRepository](../Source/Data/Craft.Repositories/Queries/QueryRepository.cs) caps lists and uses offset paging with a separate count. Test concurrent insertions and deep pages. Offer cursor pagination for large changing feeds and require a consistent snapshot for financial exports.
* [WorkspaceStore](../Templates/Accounts/Data/WorkspaceStore.cs) scopes account queries and bounds inbox results. Measure database round trips for counts and lists under load. Test role removal on an open circuit and cross-account reads, exports and background work using fresh authorization.
* Gate rollout on migration history **and** representative reads. A healthy process can still have a missing module table. Exercise backup restoration across account, records and private object stores. Assign owners for key rotation, queue lag, orphan counts, search freshness, model usage and incident response.

## Evidence and limits

Baseline [4704e59](https://github.com/sandeepksharma15/Craft_V_11/commit/4704e5978f2c0f8a3e32cb1ef464475ff23bc9e8) after Phase J. The solution contains 111 projects including 42 under Tests, four samples and one tool. This is a dependency inventory and targeted implementation review. Individual deployment environments still need validation.

| Check | Evidence | Limit |
|---|---|---|
| Fresh Release build and solution tests | .NET SDK 11.0.101, zero build warnings or errors, 3,040 passed, zero skipped, PostgreSQL search enabled | Passing tests do not quantify line or branch coverage. |
| Boundaries and package verification | Foundation checks passed. All 64 local preview packages passed verification. | The [package consumer](../.github/scripts/verify-package-consumer.py) exercises selected APIs. Add isolated install and upgrade fixtures for each recommended combination. |
| Generated applications | [Phase J CI](https://github.com/sandeepksharma15/Craft_V_11/actions/runs/53239521438) and same-source starter checks covered all six templates. Chromium visual and axe checks sampled layouts and workflows. | Repeat manual assistive technology and cross-browser checks on the release candidate. |
| Performance | One local inventory run with 10,000 rows, four readers and 100 requests measured p95 of 18.7 ms and p99 of 36.1 ms. | A single read workload cannot predict sustained write, worker, search or provider latency. |
| Additional probes | Temporary PostgreSQL 17 workflow and search fixtures, serialized AI input and local stable package metadata | Promote the reproductions above into regression tests. No live model, public feed publication or production failover was exercised. |

Nineteen packages have no direct reference from the 40 test projects named `*.Tests.csproj`. Several are tested through adapters, including Craft.AI. Map public scenarios to tests before adding more projects. Prioritize multi-tenant negative cases, two-process races, upgrades from the previous schema and package-only consumers.

## Recommended Phase K sequence

1. **Workflow maintainers** — add PostgreSQL regression tests for findings 1 and 2, correct the lookup and comparison, then run competing writers and deadline jobs.
2. **Release maintainers** — resolve finding 3, run clean stable pack and restore, and record the dependency and signing decision.
3. **AI and search maintainers** — cover multilingual limits, routing, distributed budgets and provider-specific query behavior from findings 4 and 7.
4. **Storage and worker maintainers** — automate interruption, replay, revocation and recovery tests from findings 5 and 6.
5. **Template and UI maintainers** — verify a minimal starter and full starters from packages, publish measured installation differences and complete the manual accessibility checklist.
6. **Host operators** — rehearse upgrades, restore and rollback under representative load. Record agreed latency, recovery and data-loss targets alongside observed results before approving deployment.
