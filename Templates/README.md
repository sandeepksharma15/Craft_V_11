# Start a Craft Blazor app

See [release and recovery exercises](Operations/README.md) for paired SQLite restores, latency budgets and a shared PostgreSQL AI ledger.

## Minimal starter

Run `dotnet new craft-minimal -n FirstApp` after installation or select Craft Blazor Minimal
in Visual Studio. [Preview the checklist](Previews/Minimal.png). This single-page app
has one direct Craft reference and five Craft packages including dependencies.
Dashboard, Portal and Focus have 11 direct references and 20 Craft packages each.
Choose Minimal for a custom layout with no workspace or developer portal.
The remaining starters include the portal.

## Local developer portal

Run the UI in Development and open `/docs` at the UI address. The portal includes live Razor examples,
a theme editor, setup guides, service recipes and a searchable reference for the installed Craft.Blazor.CSS assembly.
Try `/docs/reference?q=OnMouseEnter` or `/docs/design`. Download craft.config.css to the UI's wwwroot and link it
after Craft.CSS in App.razor. Review any brand.css overrides. Preview changes are temporary.

The portal uses the application's existing Blazor circuit. Its content and navigation link are gated by the Development
environment. The source is included in Portal for customization. Keep production hosts in Production.

Choose a working .NET 11 Blazor Web App with Interactive Server rendering. The generated Razor, C# and CSS belong to your project. You can run the app outside this repository without Node.js or a global Craft feed. The three layout starters need no database. Identity, Aspire and Enterprise use a local SQLite file for accounts.

| [Dashboard](Previews/Dashboard.png) | [Portal](Previews/Portal.png) | [Focus](Previews/Focus.png) |
| --- | --- | --- |
| ![Sidebar, metrics and grid](Previews/Dashboard.png) | ![Navigation, search and cards](Previews/Portal.png) | ![Single-column form](Previews/Focus.png) |
| Operations and internal tools | Service directories and self-service | Intake, onboarding and requests |

## Get the kit

Open [Solution CI on master](https://github.com/sandeepksharma15/Craft_V_11/actions/workflows/solution.yml?query=branch%3Amaster). Choose a successful run that includes this feature and download **craft-starters** under Artifacts. GitHub requires sign-in. Extract the outer archive. Keep the three project ZIPs and the template package intact. Starter and source package artifacts expire after 30 days. The source build below works independently of those downloads.

Install the .NET 11 SDK (tested with 11.0.101) and allow NuGet to restore Microsoft dependencies. The generated projects carry their matching Craft packages in a project-local folder. These preview packages are built from this repository and are not published to nuget.org.

## Visual Studio on Windows

1. Install a Visual Studio version supporting .NET 11 with the **ASP.NET and web development** workload.
2. Copy the desired **Craft.Blazor.*.zip** files, still compressed, to the **User project templates location** configured in Visual Studio. Search Options for that setting. The default is usually under Documents, Visual Studio, Templates, ProjectTemplates. Use the project templates directory, not ItemTemplates.
3. Restart Visual Studio. Choose **Create a new project**, clear filters and search for **Craft Blazor**. Choose a layout and a project name such as TrailDesk.
4. Wait for restore, then press F5. Try the checklist in Minimal or create a request and check History in a full layout. Reload to reset the sample.

To update, replace the ZIPs and restart Visual Studio. Remove them to uninstall. If the wizard is unavailable, generate a project with the CLI below and open its .csproj in Visual Studio.

## .NET CLI on Windows, macOS or Linux

From the extracted kit, install the package once using its exact filename. For example in PowerShell:

```powershell
dotnet new install (Get-Item ./Craft.Templates.*.nupkg).FullName
```

In Bash:

```sh
dotnet new install ./Craft.Templates.*.nupkg
```

Choose one command to create a new project:

```sh
dotnet new craft-dashboard -n TrailDesk
dotnet new craft-minimal -n FirstApp
dotnet new craft-portal -n TrailPortal
dotnet new craft-focus -n TrailIntake
dotnet new craft-identity -n TrailAccounts
dotnet new craft-aspire -n TrailSuite
dotnet new craft-enterprise -n TrailOffice
```

For the first example, run `dotnet run --project TrailDesk`. Open the localhost address in the output. Use `dotnet new list craft-` to check installation. Run `dotnet new uninstall Craft.Templates` before installing another build. Removing templates does not affect existing apps.

## Phase E upgrade

Open Work orders → Work order report. Choose All orders, Open or Complete. Group by team to compare subtotals and download PDF, Excel or an HTML layout for browser printing. Reports query all matching work orders independently of grid pagination and search. The preview and every download fetch fresh data. More than 500 matches returns a limit message.

Reference [Craft.Reporting](../Source/Infrastructure/Craft.Reporting/README.md) and update Shell/OrderBook.razor, OrderReport.razor, WorkOrders.cs and your store together. Identity, Aspire and Enterprise use the UI accounts database and the existing scope and owner check. No schema change is required for interactive reports. The separate [delivery adapter](../Source/Infrastructure/Craft.Reporting.Jobs/README.md) requires a configured worker, outbox and authorized subscription source. The starter does not send report email automatically.

## Phase D upgrade

All starters use [Craft.FeatureManagement](../Source/Infrastructure/Craft.FeatureManagement/README.md) in the UI host. Update the bundled packages and shared Shell files together. Merge the workspace page, WorkspaceStore and FeatureHistory migration for Identity, Aspire and Enterprise. Migrate the accounts database before serving traffic. The Enterprise records API has no new schema requirement.

In Application settings open Feature availability. Each capability has an independent rollout limit. Zero disables it and Inherit deployment clears the override. A limit of 100 cannot bypass a deployment restriction. Work-order creation also requires intake to be open. Bulk completion can be disabled without blocking individual edits. Existing starters keep both capabilities enabled by default.

Merge this example into UI appsettings.json for a dedicated tenant deployment.

```json
{
  "Tenant": "west",
  "Workspace": {
    "Plan": "pro",
    "Features": {
      "orders.create": { "Enabled": true },
      "orders.batch": {
        "Enabled": true,
        "Plans": ["pro", "enterprise"],
        "Scopes": ["tenant:west"],
        "Percentage": 50
      }
    }
  }
}
```

The account hosts use the configured scope (application or tenant followed by a colon and code). Anonymous previews always use application and a temporary preview identity. Omit Plans or Scopes for unrestricted matching. Use exact case for identifiers. Plan is a trusted deployment setting. For shared hosts resolve the active subscription by authenticated scope before evaluation. Billing and payment processing belong to the host.

## Phase C upgrade

All six starters include the [workspace language and settings guide](../Source/UI/Craft.Blazor.Application/README.md#regional-settings). Anonymous previews keep choices in the current circuit. For Identity, Aspire and Enterprise, update the bundled Craft packages and CLI together, merge the UI WorkspaceStore and WorkspaceLanguages migration, then migrate the accounts database before starting the UI. Existing rows inherit defaults. Keep deployed migrations intact. Regenerate untouched module pages to use translated headings and regional display formats. Update custom Page.tpl overrides to inject ApplicationText as Localizer.

## Phase B upgrade

Enterprise POST clients now need one Idempotency-Key UUID per create. Deploy the receipt migration, updated API, generated modules and UI together. See the [retry contract](Enterprise/README.md#safe-retries-for-creates).

Keep the CLI and generated host sources aligned. Older Enterprise starters need the [upgrade checklist](https://github.com/sandeepksharma15/Craft_V_11/blob/master/Templates/Enterprise/README.md#upgrade-from-milestone-28) before regeneration. For Identity and Aspire merge the new WorkspaceStore with the matching Craft.Blazor.Application package. Verify the inbox badge and read cursor against a populated account.

## Enterprise starter

Run `dotnet run --project TrailOffice/AppHost` and open the UI from Aspire. Register, confirm the development email and try Workspace → Asset. The nine projects separate UI accounts from API business records. The generated README covers migrations, permissions, SQL Server, PostgreSQL and local SQLite. Run `dotnet run --project TrailOffice/Tests` for the database checks.

With the matching tool installed, run `craft generate module Supplier --project TrailOffice --dry-run`. Remove `--dry-run` to create a standard module across six projects. Enterprise also includes PurchaseOrder with a child grid, database migration and line validation. See the generated README for --entity, --detail and protected regeneration. The JSON schema and inventory examples below apply to the other starters.

## Generate a CRUD module

Install the tool from the extracted kit after installing the templates. Use the same kit for both.

```sh
dotnet tool install --global Craft.Cli --source ./Tools --prerelease
dotnet new craft-identity -n MyDesk
cd MyDesk
craft generate module Product --dry-run
craft generate module Product
dotnet build
```

Run MyDesk, sign in and open Product under Records in the workspace. Use /shell in the anonymous starters. In Aspire run the generator from the solution directory. Use `--entity Domain/Asset.cs` with module name Asset to scaffold an existing annotated model. Review the generated migration and role grants before deploying.

For Visual Studio copy Tools/Craft.Entity.zip to the C# user item templates location and restart. Add a **Craft module entity** item, adjust its fields, and run the generator from the integrated terminal. See [the CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) for the supported model shape, API contract and External Tools setup.

## Customize the workspace

All starters reference [Craft.Blazor.Application](../Source/UI/Craft.Blazor.Application/README.md) from their bundled feed. Open /shell in the anonymous starters or /workspace after signing in. WorkOrders.cs shows module registration and typed grid sorting. OrderBook.razor shows validation, permission-aware actions and confirmed deletion. Set Workspace:Language to ar to try right-to-left navigation. Translate individual business pages in the host.

## Identity and Aspire

The two authenticated templates ship in the CLI package. Generate first, then open TrailAccounts.csproj or TrailSuite.slnx in Visual Studio. Choose **AppHost** as the startup project for the solution. The three classic Visual Studio ZIPs continue to provide the anonymous layouts.

```sh
dotnet dev-certs https --trust
dotnet run --project TrailAccounts
```

For the six-project starter, stop the standalone app first because the UI ports are shared.

```sh
cd TrailSuite
dotnet build
dotnet run --project AppHost
```

Use the private dashboard link in the console and open the UI over HTTPS. The API and UI run as local processes. No Docker setup is required. Register a test account and open the latest HTML message in `UI/App_Data/mail` (standalone uses `App_Data/mail`). Confirm your address, sign in and open Workspace. Try passkeys or two-factor authentication from Profile. Store recovery codes securely.

- AppHost starts the API, waits for its liveness check and supplies its address to the UI. ServiceDefaults configures discovery and optional OTLP metrics and traces.
- Domain owns the shared service record and interface. Infrastructure supplies sample data. The API requires a short-lived signed token scoped to the catalog and deployment. Identity and SQLite stay with the UI. AppHost supplies temporary development keys.
- For deployment read the generated [account guide](https://github.com/sandeepksharma15/Craft_V_11/blob/master/Templates/Accounts/README.md). Configure trusted hosts, TLS, SMTP, persistent storage, migrations and Data Protection. Never publish development mailbox contents.

### Grant administration access

Open Workspace after confirming your account. Copy its ID, verify the account and run one of the following in the UI directory with the same database and environment.

```sh
dotnet run -- --provision ACCOUNT_ID administrator
dotnet run -- --provision ANOTHER_ACCOUNT_ID auditor
```

Reload and open Administration. See the generated UI README for role assignment, suspension, auditing and optional tenant configuration. The default application scope gives confirmed accounts member access. A configured tenant requires explicit enrollment.

## Enterprise shell

Try `/shell` in the showcase, Dashboard, Portal or Focus. This preview uses sample data and resets on reload. In Identity and Aspire, open `/workspace` after signing in for the SQLite-backed version.

1. Create a work order, then press Ctrl+K or ⌘+K and search by subject, team or number.
2. Complete the order and check Notifications. Mark messages as read.
3. Change theme and density in Preferences. Reload to verify the saved choices in an authenticated starter.
4. As an administrator, open Application settings to rename the workspace, post a notice or pause intake. Use Workspace.Navigation in appsettings.json to group and reorder links.

The [application guide](https://github.com/sandeepksharma15/Craft_V_11/blob/master/docs/Application-Foundation.md#milestone-18--enterprise-shell) describes the component and storage boundaries.

## Layout customization and scope

See the [application foundation](https://github.com/sandeepksharma15/Craft_V_11/blob/master/docs/Application-Foundation.md) for the startup sequence and deployment checks. In the showcase, open `/layouts` to start from an empty SDK app with copyable Workbench, Review and Reader examples.

Start with MainLayout.razor, Pages/Home.razor and wwwroot/brand.css. Each generated README explains routing, component files, the local package feed and deployment. The dashboard and portal include /new. Focus places the form at /. All three expose /requests. Theme, compact density and records live in the current interactive session. Authentication, persistent storage and production hosting are application decisions. The launch profiles use localhost HTTP.

Preview the shared layouts at `/starters` in the [showcase](../Samples/Craft.CSS.Showcase) with `dotnet run --project Samples/Craft.CSS.Showcase`. Switch layouts to compare the same sample records. The gallery uses buttons to stay on one page. Generated apps use real routes.

## Build from source

From the repository root, follow [local NuGet packaging](../docs/NuGet-Packaging.md) first. Then use Python 3.10+ and the same version as your package feed:

```sh
python3 Templates/pack.py artifacts/packages 11.0.0-preview.1 artifacts/starters
python3 Templates/verify.py artifacts/starters 11.0.0-preview.1
```

Packing the account pages uses the .NET 11.0.101 Blazor Individual Accounts scaffold. Review changes to its markup and security flows on SDK upgrades. The verification script needs OpenSSL for temporary test keys. For the authenticated workspace browser tests, install Python Playwright and Chromium, then set CRAFT_SHELL_BROWSER=1 before running verify.py. Use a fresh output folder and a unique version for changed packages. The verifier uses an isolated template installation, compares each Visual Studio manifest and file against CLI output, then publishes and starts the generated projects on loopback. Use `python3 Templates/verify_layouts.py` to test the independent SDK layouts. It does not automate the Windows IDE. To exercise the live gallery and all three running apps, use Python Playwright and Chromium:

```sh
python3 .github/scripts/verify-craft-starters.py http://localhost:5270 --apps http://localhost:5241 http://localhost:5242 http://localhost:5243 --axe /path/to/axe.min.js
```

Replace the first URL with the showcase origin. The optional --apps origins are in Dashboard, Portal, Focus order. Omit --apps for the gallery alone.

## Work-order productivity

- Use Alt+Shift+D outside an input or search for Toggle density with Ctrl+K or ⌘+K.
- Type at least two characters in Find in My work orders. Select a result to view details or edit. The lookup returns up to ten matches.
- Add a grid view, adjust its columns, order, widths, frozen columns, page size and sorting, then use **View settings → Save view**. Choose it again on your next visit in this browser.
- Select up to 100 records, choose **Complete selected**, then confirm. If any revision changed, refresh and reselect. The entire batch must succeed.
- Leave an unfinished edit and reopen the same record and revision in this tab to restore it. Cancel discards it. Drafts use protected session storage. Browser restrictions, expired keys or closing the tab can prevent recovery.

WorkOrders.cs defines the editable fields and allowed teams. OrderBook.razor shows the reusable CrudPage and details template. The authenticated starters enforce ownership, revisions and permissions in WorkspaceStore.cs.

### Inventory reference application

Run `craft generate module Inventory --inventory` in the starter root and rebuild. Open Records → Inventory. Create a supplier, warehouse and category, then add products from the category's related records. Record receipts as positive quantities and issues as negative quantities. Stock totals are grouped by product and warehouse. The anonymous starters use temporary data. Identity and Aspire require the generated migration and keep each account's records private.

Use `--schema path/to/Inventory.json` instead of `--inventory` to customize the example from the kit's Tools folder. The kit also includes Tools/Templates for source overrides. Keep .craft-files under version control. See the [CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) for guarded regeneration, the API and storage limits.

### Updating a generated module

Use the matching Craft.Cli and Craft.Blazor.Application packages from this kit. Keep the generated .craft-files manifest under version control. Run the preview before writing changes.

```sh
craft generate module Inventory --inventory --regenerate --dry-run
craft generate module Inventory --inventory --regenerate
```

For a custom schema, substitute `--schema Inventory.json` for `--inventory` in both commands. New collections and optional fields are supported. Renames, removals, required additions and changes to existing fields or balance definitions need a separately planned data migration. Preserve archived records and links. Break cycles of required lookups by making at least one lookup in each cycle optional.

Inventory prompts before leaving modified forms. Cancel intentionally discards the current form. The page keeps drafts in memory and stores no recovery copy in the browser. Generated API validation responses use ProblemDetails with a stable code and field errors. On a revision conflict, refresh and reconcile the record before resubmitting.

### Inventory at scale

In Records → Inventory, filter or sort a collection, then choose Apply filters. The list fetches 20 records at a time. Browse under a related record to filter by its parent. Lookups have independent search and paging and keep selected values visible. The anonymous starters include an optional 45-category example. Their data stays in the current circuit.

Identity and Aspire start with private inventory. In Warehouse access, find your account ID. As a warehouse owner, expand Share on one warehouse, enter the recipient's account ID and choose Read or Adjust. Read shares the product catalogue (SKU and name), this warehouse and its movement history, including audit metadata. Adjust additionally permits new receipts and issues. Share the owner ID with the recipient so they can enter it under Warehouse access. Only the owner can edit, archive, restore or delegate access. Revoke removes the grant on the next operation. Archiving a warehouse also removes its grants. Application and tenant permissions still apply.

For stale edits, compare the current revision with the draft. Load current values discards draft changes. Review my changes on latest reapplies the fields you changed, including any overlapping changes. Review and save explicitly. A concurrent write can cause a new conflict.

**Upgrade from Milestone 23.** Back up SQLite, stop writers and regenerate the related module with the matching CLI. Review the new UpgradeInventoryV2.cs migration, build and run the UI host with `--migrate` before starting the new version. For Aspire, migrate the UI project. Development startup migrates automatically. Use a restored copy to rehearse first. The migration stamps existing documents, including archived records, with version 2. It adds generated columns, indexes and warehouse grants. The previous Create migration stays intact. Older writers cannot write version 2 documents. Restore the backup for an application rollback. The downgrade migration removes grants. A business schema rename still requires a separate data migration.

**API change.** The former unbounded GET now requires a table and returns items, more and labels. Update clients to use `GET /api/modules/inventory/?table=Product&page=1&size=20` and request subsequent pages while more is true. The [CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) describes the remaining endpoints.

## Milestone 25 operations

Use the matching CLI, starter and library versions from one kit. Use the .NET 11 SDK (verified on 11.0.101).
The kit includes VERSION and SHA256SUMS. From a trusted, freshly extracted kit on Linux run
`sha256sum -c SHA256SUMS` before installation. Keep a copy of each deployed kit with its deployment record.

For related modules, a failed save focuses the invalid field. After a conflict, choose Load current values to
discard the draft or Review my changes on latest to merge your changed fields. Check any unavailable relationships
and save explicitly. Open Activity history to inspect revisions and stock amounts. Anonymous examples reset with the circuit.

In Identity and Aspire, warehouse owners can review grants under Share. Choose Change or Revoke and confirm
with Update access. Administrators with directory access can find a confirmed account by email. Other owners use an
account ID. An adjustment grant also requires module write permission. GET /api/modules/inventory/grants?warehouse=ID
lists an owner's grants. GET /api/modules/inventory/history lists the caller's own activity feed including adjustments
posted by others. Both support page numbers starting at 1 with 20 results per page.

**Upgrade from Milestone 24.** Stop writers, back up the SQLite database and retain the old binaries.
Use the matching CLI to run `craft generate module Inventory --inventory --regenerate --dry-run`, review the result,
then repeat without `--dry-run`. Use the original schema for custom modules. Build and run the published UI host with
`--migrate` before serving traffic. The V3 migration adds an activity table. It leaves document format 2 unchanged.
Existing records have no retroactive history. Roll back by restoring the matching database backup and binaries.
History contains account IDs and operational metadata. It is removed when the owning account is deleted.
Configure retention and external archival separately if your deployment requires tamper-resistant records.

## Purchase approvals

In the workspace open Application settings as an administrator and try Purchase approval.
Delegate to Jo, advance to the deadline, approve as Lee and then approve as Kim.
Restart to try rejection. The example uses simulated people and keeps history only while mounted.
Existing apps can copy ApprovalDemo.razor and its FeatureSettings.razor entry and add the matching
Craft.Workflow package. No schema change is needed for this demo. For real requests, supply authenticated
actors and trusted routing. See the Infrastructure recipe in /docs and the optional Craft.Workflow.Jobs package.

## Document review

Open Application settings as an administrator. In Document review, submit a revised policy, approve it
or request a correction, and compare versions. The example uses in-memory sample text and simulated actors.
No file or database configuration is needed. To upgrade an existing starter, reference the matching
Craft.Documents.Management package and copy DocumentDemo.razor and its entry in FeatureSettings.razor.
For durable storage see the Infrastructure recipe in /docs and the Craft.Documents.Storage setup guide.

## Workspace search

Open Work → Workspace search from the menu or command palette. Type “trav” to try suggestions or
search for “receipts” to find a guide by its contents. Select a hit to read its details.
This example uses two guides and the latest 100 authorized work orders, indexed on demand.
Session history stays in memory. Existing starters can copy WorkspaceSearch.razor and the WorkModule
page registration from Shell/WorkOrders.cs and reference the matching Craft.Blazor.Search package.

For larger datasets, install Craft.Search.PostgreSQL in the server, provision the GIN indexes and pg_trgm
and replace the in-memory FindAsync implementation with a shared index and live permission checks.
Use Craft.Search.Jobs for synchronization and Craft.Search.Documents for approved text versions.
The Infrastructure section of /docs includes a PostgreSQL recipe.

### Advanced workspace search

Try “trip” in English or “voyage” with the French dictionary. Choose Hybrid and try “hotel”.
The demo uses a small offline concept vocabulary and no remote model. Use the facet buttons to narrow
a submitted search. Save “travel” with alerts, add a sample guide and check twice to see change detection.
Saved searches and analytics reset when leaving this page. In an existing app update WorkspaceSearch.razor,
copy ExampleEmbeddings.cs and upgrade Craft.Blazor.Search with its matching Craft.Search.Advanced dependency.

For a shared deployment configure PostgreSqlSavedSearchStore, an approved ISearchEmbedder and the
optional pgvector schema. The /docs Infrastructure guide includes an advanced search recipe.

## Guide assistant

Open Work → Assistant or use the command palette. Ask about receipts or summarize work orders.
GuideChatClient quotes sample guide text locally and uses the first sentence for summaries. No
remote model, credentials or real account data are required. Conversation state and usage reset on navigation.

To upgrade an existing starter copy GuideChatClient.cs, WorkspaceAssistant.razor and the WorkModule page
registration. Reference matching Craft.Blazor.AI and Craft.AI.Search packages. To use a real model, select
a host-owned provider, replace the demo actor and ledger with server-authorized versions and use the
Infrastructure recipes in /docs. Review grants and data classification before enabling hosted processing.
