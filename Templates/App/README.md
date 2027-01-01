# CraftStarter

## Local developer portal

Run the UI in Development and open `/docs` at the UI address. The portal includes live Razor examples,
a theme editor, setup guides, service recipes and a searchable reference for the installed Craft.Blazor.CSS assembly.
Try `/docs/reference?q=OnMouseEnter` or `/docs/design`. Download craft.config.css to the UI's wwwroot and link it
after Craft.CSS in App.razor. Review any brand.css overrides. Preview changes are temporary.

The portal uses the application's existing Blazor circuit. Its content and navigation link are gated by the Development
environment. The source is included in Portal for customization. Keep production hosts in Production.

Run with the .NET 11 SDK using `dotnet run` or press F5 in Visual Studio with ASP.NET and web development installed. Open the localhost URL printed in the console. Change the development port in Properties/launchSettings.json if it is already taken.

## Make it yours

1. Set the brand and theme defaults in appsettings.json and navigation in MainLayout.razor. Edit the colours in wwwroot/brand.css and layout rules in wwwroot/starter.css.
2. Start at Pages/Home.razor. Add a Razor component with an @page directive under Pages, then link to it from MainLayout.razor.
3. Edit UI/StarterForm.razor and UI/StarterList.razor to change the input and grid. UI/RequestBoard.cs holds invented sample records. The board lives in the interactive layout and resets on reload.
4. Keep CraftPackages under source control while using the bundled preview. It supplies Craft @@VERSION@@ for this project. Other dependencies restore from your configured NuGet sources. To upgrade, replace all bundled Craft packages together and update the version in the project file. The feed is excluded from publishing.

## Before deployment

Add authentication, authorization, persistent storage, server validation and HTTPS appropriate for your hosting environment. The local profile is HTTP on localhost. This starter includes no accounts, secrets, external database or telemetry. Publish with `dotnet publish -c Release`. Interactive Server requires a persistent browser connection. Review LICENSE.txt before distributing Craft.

## Hosting

Program.cs owns middleware and endpoints. Hosting/ApplicationServices.cs registers features explicitly. Override settings with Application__Name, Application__Compact, Application__Dark and Application__HttpsPort. Invalid or unknown Application keys stop startup. Restart after changing settings.

Outside Development, configure TLS, AllowedHosts and the public HTTPS port (443 by default). If TLS ends at a reverse proxy, configure trusted forwarded headers before HTTPS redirection to avoid a redirect loop. Probe /health/live over HTTPS for process liveness. Add a separate readiness check before introducing shared storage. Never store credentials in appsettings.json.

## Enterprise shell preview

Choose Enterprise shell or visit /shell. Try Ctrl+K or ⌘+K, edit a work order, check Notifications, and change the theme in Preferences. The preview has a separate, in-memory DemoWorkspace and resets on reload. It does not alter your request board. Customize the menu through Workspace.Navigation in appsettings.json and register pages in Shell/WorkOrders.cs. Craft.Blazor.Application supplies the layout and workspace stylesheet. Add overrides in wwwroot/brand.css after the workspace styles. Try العربية for right-to-left navigation. For authenticated access, durable settings and SQLite orders, use craft-identity or craft-aspire.

## Work-order productivity

- Use Alt+Shift+D outside an input or search for Toggle density with Ctrl+K or ⌘+K.
- Type at least two characters in Find in My work orders. Select a result to view details or edit. The lookup returns up to ten matches.
- Add a grid view, adjust its columns, order, widths, frozen columns, page size and sorting, then use **View settings → Save view**. Choose it again on your next visit in this browser.
- Select up to 100 records, choose **Complete selected**, then confirm. If any revision changed, refresh and reselect. The entire batch must succeed.
- Leave an unfinished edit and reopen the same record and revision in this tab to restore it. Cancel discards it. Drafts use protected session storage. Browser restrictions, expired keys or closing the tab can prevent recovery.

WorkOrders.cs defines the editable fields and allowed teams. OrderBook.razor shows the reusable CrudPage and details template. The authenticated starters enforce ownership, revisions and permissions in WorkspaceStore.cs.

## Generate a module

Install Craft.Cli from the kit's Tools folder. Run `craft generate module Product --dry-run`, then `craft generate module Product` and rebuild. For an existing annotated entity add `--entity path/to/Product.cs`. The generator creates editable source under Modules and refuses to overwrite existing modules by default. Review [the CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) before deployment.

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
