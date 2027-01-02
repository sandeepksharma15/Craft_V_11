# Craft readiness after Phase K

[Production readiness findings and recommended work](Readiness-Review.md) · [Package inventory](Package-Inventory.md)

## Phase K release checks

* Run workflow persistence tests with CRAFT_WORKFLOW_POSTGRESQL against an isolated PostgreSQL server with database creation rights. The test creates and drops its own random database. Check both stale revisions and scoped lookups.
* Follow the [stable packaging rehearsal](NuGet-Packaging.md#phase-k-stable-rehearsal). Approve and sign the final artifacts separately.
* Test [shared AI limits](../Source/Infrastructure/Craft.AI/README.md#production-budgets) with CRAFT_AI_POSTGRESQL against a disposable database. Pin [saved search syntax](../Source/Infrastructure/Craft.Search.Advanced/README.md) when creating plans. Review older plans on provider changes.
* Schedule [unlinked upload reviews](../Source/Infrastructure/Craft.Documents.Storage/README.md) and verify [alert delivery receipts](../Source/Infrastructure/Craft.Search.Jobs/README.md) with the real receiver.
* Install [Minimal](../Templates/README.md#minimal-starter) or a full starter. Check tab order, focus, zoom, contrast, labels, progress and status announcements with the assistive technologies your users rely on.
* Rehearse [recovery, rollback and latency budgets](../Templates/Operations/README.md). The generated Enterprise verifier checks the SQLite pair. Repeat the drill with deployment-specific keys, files and database providers before rollout.

## AI assistants

Review [AI governance and request limits](../Source/Infrastructure/Craft.AI/README.md). Keep credentials and model routing on the server. Require explicit hosted-provider permission, reauthorize retrieval and tools, and test sensitive-data handling, invalid JSON, cancellation and model availability. The offline example is deterministic. Validate model accuracy and spend separately before enabling a live endpoint.

## Advanced search

Apply the updated PostgreSQL schema before using Phase I. Provision pgvector and saved-search storage separately as needed. Protect saved terms, verify tenant boundaries on replays, benchmark exact cosine ranking and test idempotent alert delivery. See [advanced search](../Source/Infrastructure/Craft.Search.Advanced/README.md).

## Search

Provision [PostgreSQL search](../Source/Infrastructure/Craft.Search.PostgreSQL/README.md) with pg_trgm. Test queries, index rebuilds, stale grants, purge events and recovery under production workloads. Resolve access from trusted server data for results, suggestions and selection. The starter uses a bounded in-memory example.

## Document management

Follow the [storage setup](../Source/Infrastructure/Craft.Documents.Storage/README.md). Test retention expiry, revoked access, interrupted deletion and competing approvals on the production provider. Bind the file partition to the same trusted scope as the actor. Keep document content private and serve previews as escaped text.

## Approval workflows

Before enabling [durable workflows](../Source/Infrastructure/Craft.Workflow.Jobs/README.md), test stale browser commands, reviewer revocation, cross-scope access, worker downtime and concurrent decisions. Use canonical recipient IDs across tenants. Preserve old definition versions and protect audit records. The included settings example uses simulated actors and temporary data.

## Reporting

Verify report permissions again on download. Exercise the record limit and test PDF glyphs for your data. Use the HTML print layout for complex scripts. For scheduled delivery test revocation, tenant isolation, worker retries and attachment limits with a capture provider before enabling mail. See [delivery guidance](../Source/Infrastructure/Craft.Reporting.Jobs/README.md).

## Feature rollouts

Review [starter policy and migration](../Templates/README.md#phase-d-upgrade). Rehearse disabling a capability while a confirmation is open. Verify the server refuses it, inspect FeatureHistory and test restoration. Exercise the deployed plan and tenant scope on every instance. Keep account identifiers stable and protect audit records.

## Regional settings

Migrate the UI account store and follow the [settings checklist](../Source/UI/Craft.Blazor.Application/README.md#regional-settings). Confirm French date and decimal formatting, Arabic direction, account isolation and default inheritance after refresh. Review untranslated business pages and validation before advertising support for a locale.

## Enterprise create retries

Run the [receipt migration and client upgrade](../Templates/Enterprise/README.md#upgrade-from-milestone-28). Send two simultaneous requests with one key, restore the same draft in a refreshed tab and check for a single record. Test changed fields (409), revoked write access (403) and deletion before replay (410). Verify retention and scheduled cleanup. Outside the configured window reconcile manually. The Phase A guidance on uncertain outcomes still applies to updates, deletes and older clients.

## Choose a starting point

| Goal | Starting point | Dependencies and storage |
| --- | --- | --- |
| Style HTML | [Craft.CSS](../Source/UI/Craft.CSS/README.md) | Native CSS and optional token overrides |
| Add controls to Blazor | [Craft.Blazor.CSS](../Source/UI/Craft.Blazor.CSS/README.md) | .NET 11, static assets and interactivity for actions |
| Build a single-page Blazor app | [Minimal](../Templates/README.md#minimal-starter) | Five Craft packages, local checklist state |
| Learn layouts | [Starter gallery](../Templates/README.md) | Dashboard, Portal and Focus use temporary circuit data |
| Persist work | [Identity](../Templates/Accounts/README.md) | UI owns authentication, SQLite, migrations and generated business records |
| Orchestrate services | [Aspire](../Templates/Aspire/README.md) | Same UI ownership plus a separate catalog API, Domain, Infrastructure and ServiceDefaults |
| Generate API-owned records | [Enterprise](../Templates/Enterprise/README.md) | Separate UI accounts and records API. SQLite locally, SQL Server or PostgreSQL for business records. Includes a typed purchase order example. |

## Phase A release checks

1. Use matching packages, templates and CLI. Generated applications are source copies. Updating a package alone will not update their code. See the [Enterprise upgrade checklist](../Templates/Enterprise/README.md#upgrade-from-milestone-28).
2. With production settings, run the new API against a disposable copy of the previous records database. If a required migration is absent, expect /health/live to return 200 and /health/ready to return 503. Run the migration command once, check readiness again and exercise each deployed module. A migration history check cannot detect every manual schema change.
3. Submit invalid data, revoke access and edit a stale revision in separate tests. For an uncertain create, follow [Enterprise create retries](#enterprise-create-retries) with the same key and unchanged payload within retention. For updates, deletes, older clients or expired receipts, reconcile stored state before retrying.
4. Open a populated inbox. Verify the unread badge counts older messages. After opening the page, insert a message and mark all as read. The new message must remain unread.
5. Confirm the [account closure policy](../Templates/Enterprise/README.md#account-closure) and the restore procedure for both stores. Verify authentication, ownership and retention after closure. Test restores only on isolated infrastructure.

The generated SQLite app is a single-host starting point. Validate hosting, backup, availability and recovery requirements before taking live data. Keep business transactions under one owner. For an independent API deployment, move the use case and authorization with the transaction. Repository provider tests alone do not establish generated module compatibility with other databases.

## Compatibility and deployment

| Component | Contract |
| --- | --- |
| SDK | .NET 11, CI uses 11.0.101 |
| Library, CLI and templates | Match the kit VERSION across all inputs |
| Related documents | Format 2, V3 adds activity storage |
| Related API | GET /api/modules/inventory/?table=Product&page=1&size=20 returns items, more and labels |
| Enterprise | Apply API and UI migrations independently. Keep the generated module manifest and immutable migration files. |
| Upgrade | [Rehearse regeneration and migration](../Tools/Craft.Cli/README.md#milestone-25-operations) on a restored copy |

1. Use a clean checkout and an empty kit directory. [Build and verify the packages](NuGet-Packaging.md), then run the [starter verifier](../Templates/README.md). Keep the exact source commit, kit and checksums with the deployment. Checksums detect changes relative to a trusted manifest. CI downloads expire in 30 days. Archive approved releases separately.
2. Configure HTTPS, trusted hosts, mail, data protection keys, secrets, backups and operator roles. Verify account confirmation, session revocation, access after suspension, explicit revocation and the scope of catalogue sharing. Confirm that directory search is restricted to authorized administrators.
3. Stop writes and back up the database. Test a restore and rehearse the UI migration. Validate foreign keys, revision counts and balances. Keep old binaries and the matching database for rollback. Never run old and new writers together.
4. Measure production-shaped workloads. Set CRAFT_INVENTORY_BENCHMARK=50000 for the disposable Identity verifier. It measures first and deep pages, search, aggregation and 100 requests across four readers. Tests race revisions and stock issues separately. Size the real deployment using its own data skew, mixed traffic, memory and lock waits.
5. Activity records show who changed a record, its revision, stock quantities and grant changes. The feed is owner-scoped, starts at migration and follows account deletion. Plan archival and deletion policies. For external effects verify destination deduplication, retries and dead-letter handling.

## UI verification

The showcase job runs Chromium workflows and axe checks plus Firefox and WebKit checks for theme, narrow form, RTL, grid and validation. It stores full screenshots for 14 days. Chromium compares dimensions and reduced colour images to the reviewed files in .github/scripts/visual. Run verify-rendering.py against a local showcase with --axe pointing to the pinned axe script. Use --update only when reviewing a deliberate visual change. Inspect the full images before committing new references.

Before accessibility sign-off, manually check keyboard-only operation, 200% and 400% zoom, NVDA and VoiceOver. Check reading order, focus recovery, dialog dismissal, conflict announcements, field descriptions and high contrast. Automated checks cover a subset of these interactions.
