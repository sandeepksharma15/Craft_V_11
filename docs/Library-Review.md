# Craft V11 library review

See the [Phase J review](Readiness-Review.md) for current findings and the [package inventory](Package-Inventory.md) for dependency counts.

**Historical status after Phase A.** [Readiness](Readiness.md) covers all six starters. Enterprise checks migration history, handles uncertain writes and bounds inconsistent page totals. Account-backed inboxes use bounded pages. See the [Enterprise guide](../Templates/Enterprise/README.md) for the two-store account lifecycle. Shared idempotency, snapshot pagination, automated data disposition and a full operational dashboard remain separate work.

## Historical review after Milestone 22

**Milestone 25 update.** See [current readiness and deployment checks](Readiness.md). The original findings below are historical. Related workflows now support database paging, grants, conflict review and scoped activity history. License placeholders have been replaced.

Baseline [5c974e5](https://github.com/sandeepksharma15/Craft_V_11/commit/5c974e54fa7c68b44cde48f16dc7a71a581fa196) · [Solution CI](https://github.com/sandeepksharma15/Craft_V_11/actions/runs/52886490757)

**First priority for applications with saved data** is a safe upgrade path for related modules. The file manifest protects source edits. Database documents need their own compatibility checks. For public distribution, resolve the license notice before publishing.

## Milestone 23 follow-up

The findings below describe the Milestone 22 baseline. The [generator](../Tools/Craft.Cli/README.md) now rejects incompatible schema changes and mandatory lookup cycles. Related editors track unsaved changes without storing a browser copy. Generated APIs return structured rule failures. The [showcase job](../.github/workflows/solution.yml) runs the ten Chromium suites with axe-core. The retry delay tests now inspect requested delays directly.

Breaking schema changes still require explicit migration of existing data. Cross-browser and visual regression coverage, scale and operational readiness remain separate work.

## Scope and evidence

The inventory covers all 45 source projects, four samples, Craft.Cli and 36 test, support and probe projects. The solution contains 85 projects. The remaining [package probe](../Tests/Packaging/PackageProbe/PackageProbe.csproj) exercises external consumers separately. Each source project has a README. The review checked project membership, dependency checks, packaging, workflow coverage and selected implementation paths. It did not inspect every method or certify any deployment.

| Area | Source projects | What was checked |
| --- | ---: | --- |
| Core | 6 | Foundation boundaries, query limits and paging contracts |
| Data | 7 | Page consistency, scoped persistence and outbox delivery |
| Infrastructure | 11 | Job and email retries, delivery ownership and operational limits |
| Security | 7 | Identity model integration, tenant scope and starter permission grants |
| Web | 4 | HTTP client error handling and generated endpoint compatibility |
| UI | 10 | CSS output, grid integration, workspace editing and browser checks |

At the baseline, every local branch tip and all 42 fetched GitHub branch tips were reachable from master. The working tree matched the remote tree. Generated build directories, caches, private settings and local ZIP copies are outside that comparison. The repository contains the kit sources and packaging scripts. The workflow retains its packaged downloads for seven days.

## Milestone 24 follow-up

[Generated relational modules](../Tools/Craft.Cli/README.md#inventory-at-scale) now page reads and lookups. SQLite validates revisions, scoped grants, dependencies and stock totals in one transaction. Warehouse sharing is opt-in. The v2 upgrade includes a data migration and the kit verifier can benchmark large datasets. The historical deployment table below records the original baseline. Deployment-specific load testing, retention, data transformations and custom access policy review still apply.

A development run with 50,000 synthetic stock movements in one warehouse for one product measured 7.3 ms for the first 20 records, 27.2 ms for page 2,500, 9.7 ms for a lookup and 262.2 ms for grouped balances. These are median local API round trips over five requests after warm-up on a shared Linux host. They illustrate the cost of aggregation for a single large group. They do not predict concurrent production performance. Set `CRAFT_INVENTORY_BENCHMARK=50000` when [verifying the kit](../Templates/README.md) to repeat the measurement.

## Observed problems

### 1. Regeneration can strand persisted records

**High impact for existing installations.** Reproduced in a disposable account-style starter using the generated rules. Generate Stock from a schema with a Vendor collection and required Name field. Save a Vendor named ACME using Rules.Apply and serialize the entry. Rename Vendor to Supplier and regenerate with the same module name and `--regenerate`. Generation succeeds. Deserializing the saved entry and reading Label throws `Sequence contains no matching element`.

[Output.cs](../Tools/Craft.Cli/Output.cs) checks file hashes and migration text. The [generic migration](../Tools/Craft.Cli/Files/RelatedMigration.tpl) stays unchanged when a collection changes. [Rules.tpl](../Tools/Craft.Cli/Files/Rules.tpl) resolves old table names against the current schema with Single. A field rename can also leave values the new validator rejects.

**Until fixed**, preserve stored identifiers, back up the database and migrate documents and links explicitly before deploying schema changes. Add a versioned schema comparison to dry run and regeneration. Test an upgrade from a populated previous version, including archived rows, links and rollback. Reject unmapped removals and renames before writing files.

### 2. Required relationships can prevent all initial inserts

The CLI accepted this schema in a dry run. Each lookup requires an existing active record. Neither record can be created first through the single-record API.

```json
[
  {"Name":"Buyer","Fields":[{"Name":"Name"},{"Name":"Other","Target":"Vendor"}]},
  {"Name":"Vendor","Fields":[{"Name":"Name"},{"Name":"Other","Target":"Buyer"}]}
]
```

Make one edge optional to allow initial entry. [Blueprint.cs](../Tools/Craft.Cli/Blueprint.cs) should reject cycles formed entirely by required edges, including required many-value lookups. Test a three-node cycle and a valid optional edge.

### 3. Related forms bypass the workspace unsaved-change guard

The [related editor](../Tools/Craft.Cli/Files/RelatedPage.tpl) stores changes in a local dictionary. It does not signal [WorkspaceEdits](../Source/UI/Craft.Blazor.Application/WorkspaceEdits.cs). Its navigation check therefore cannot distinguish a modified inventory form from a clean page. Connect dirty state to the shell and test staying, leaving, cancelling, failed validation and successful save. Keep draft persistence opt-in for sensitive fields.

### 4. Generated HTTP errors lose detail in the shared client

The [related API](../Tools/Craft.Cli/Files/RelatedApi.tpl) returns JSON strings for rule failures and conflicts. [HttpServiceBase](../Source/Web/Craft.HttpServices/Services/HttpServiceBase.cs) expects a problem object and falls back to status-based errors on JSON conversion failure. The server-side Blazor page calls the service directly, so its successful validation tests do not exercise this integration. Return ProblemDetails with stable codes and field errors. Test a duplicate SKU and a stale revision through the typed HTTP client.

### 5. Showcase checks are missing from continuous integration

[Solution CI](../.github/workflows/solution.yml) checks CSS generation, starter flows and published catalog hosts. The ten standalone verify-craft scripts, including the [inventory and accessibility checks](../.github/scripts/verify-craft-starters.py), are outside the workflow. Browser jobs install Chromium. Add a showcase job with axe-core, then exercise critical forms, grid navigation, dialogs and RTL in Firefox and WebKit. Retain failure screenshots and use reviewed baselines for responsive layouts. Automated checks should be supplemented by keyboard and screen reader review.

## Deployment decisions and limits

| Priority | Evidence and consequence | Acceptance check |
| --- | --- | --- |
| Before public release | [LICENSE.txt](../LICENSE.txt) still has year and owner placeholders. [Package metadata](../Source/Directory.Build.props) includes the license. CI downloads expire. | Confirm the copyright holder and year, verify packaged notices and choose a versioned distribution and retention policy. Follow the [packaging checklist](NuGet-Packaging.md). |
| Before shared inventory | [AccessPolicy](../Templates/Accounts/Administration/AccessPolicy.cs) grants all generated writes to members and administrators. [RelatedStore](../Tools/Craft.Cli/Files/RelatedStore.tpl) isolates records by scope and account. Two warehouse staff in the same tenant see different stock. | Decide between personal and shared stock. For shared stock define warehouse membership and explicit read, adjustment and restore grants. Test two colleagues, a different tenant, a revoked membership and simultaneous issues. Preserve the existing isolation by default. |
| Before growing data volumes | RelatedStore loads every account document including archives for reads and transactional validation. The page resolves labels by repeatedly scanning rows. The links table enforces references but does not page the UI. | Measure latency, memory and write contention against expected account sizes. Page lists and lookups, index active keys and aggregate balances transactionally. Include a correctness test for concurrent stock issues. |
| Before relying on audit history | Generated entries retain creation and latest change metadata. Restore clears Deleted. Existing access history tracks role changes. [LoginHistory](../Source/Security/Craft.Identity/Models/LoginHistory.cs) has a model and interface without a library persistence lifecycle. | Specify which business and sign-in events must be retained. If required, record immutable changes with actor, scope and revision in the same transaction. Test archive and restore history plus retention. |
| Before external side effects | [Outbox](../Source/Data/Craft.Outbox/README.md) retries after lost acknowledgements. [Email jobs](../Source/Infrastructure/Craft.Emails.Jobs/README.md) document potential duplicate delivery. | For non-repeatable effects, use destination deduplication with stable IDs. Test a crash after acceptance and before acknowledgement. Define dead-letter monitoring, replay authority and retention. |
| Where consistent totals matter | [ReadRepository](../Source/Data/Craft.Repositories/ReadRepository.cs) and [QueryRepository](../Source/Data/Craft.Repositories/Queries/QueryRepository.cs) count and fetch separately. Concurrent changes can make totals disagree with rows. | Define consistency per workflow. Exercise concurrent inserts and deletes on the chosen provider. Use a suitable snapshot for reconciliations and a stable cursor for sequential browsing when required. |

The deployment rows describe decisions for specific applications. They do not imply that every Craft host needs a new framework dependency. The [starter guide](../Templates/README.md), [CLI guide](../Tools/Craft.Cli/README.md) and [integration backlog](../TODO.md) cover setup and further work.
