# Craft.Cli

Generated CRUD pages inject ApplicationText as Localizer for column titles, details and regional formatting. Update custom Page.tpl overrides and both Craft.Blazor packages together before regenerating.

Generate editable source for a Craft Blazor starter with the .NET 11 SDK. Install the CLI from the extracted starter kit. Use a local tool manifest for a team project or install the command globally on your development machine.

Enterprise generation requires the matching receipt-enabled host. Merge the [Enterprise upgrade](../../Templates/Enterprise/README.md#upgrade-from-milestone-28) before regenerating. RequestKey is reserved for protected draft recovery.

```sh
dotnet tool install --global Craft.Cli --source ./Tools --prerelease
dotnet new craft-identity -n MyDesk
cd MyDesk
craft generate module Product --dry-run
craft generate module Product
dotnet build
dotnet run
```

Install the kit's Craft.Templates package first. For a project-local install run `dotnet new tool-manifest`, then `dotnet tool install Craft.Cli --local --source /path/to/kit/Tools --prerelease` and invoke `dotnet craft generate module Product`. Use `dotnet tool update` with the same source to upgrade. Keep the private tool package available to developers restoring the manifest.

## Existing entities

Run from the app or Aspire solution directory, or specify the directory with `--project`. The optional `--entity` argument resolves from the current directory. Use an existing source file that the UI can reference, including an Aspire Domain file.

```sh
craft generate module Asset --project MySuite --entity MySuite/Domain/Asset.cs
```

```csharp
using System.ComponentModel.DataAnnotations;

namespace Business;

public sealed class Asset
{
    public long Id { get; set; }
    public long Revision { get; set; }

    [Display(AutoGenerateField = true), Required, StringLength(80)]
    public string Description { get; set; } = "";

    [Display(AutoGenerateField = true), Range(0, 100000)]
    public int Quantity { get; set; }

    [Display(AutoGenerateField = true)]
    public DateOnly Purchased { get; set; }
}
```

The tool reads C# syntax with Roslyn. It does not build or execute the input project. Use one public non-generic class in a namespace with public get/set auto-properties. Id and Revision must be long. Property and class names use PascalCase ASCII letters and digits. Mark 1–32 fields with Display(AutoGenerateField = true). Include a required string with StringLength for the display column. Unmarked properties are omitted from generated DTOs, queries and storage. Use a dedicated model when your domain has additional invariants.

Supported field types are string, bool, int, long, decimal, DateOnly and DateTime. Use short annotation names and literal arguments for Display, Required, StringLength, EmailAddress, AllowedValues and Range. Range also accepts typeof with the field's own type. Every string needs Required and StringLength. Supply a custom implementation for relationships, nullable fields, inheritance or domain methods. Validate the generated code with a build.

The command stages new files in a temporary directory and moves them to Modules/Asset only after generation succeeds. It refuses existing module names by default. Generated code is yours to edit. Add follow-up migrations for later schema changes. Keep previously applied migrations intact.

## Generated behavior

- All starters discover compiled StarterModule subclasses in the UI assembly at startup. The module registers its page, service, searchable menu entry and read/write permissions. No edits to Program.cs are required.
- The list supports paging, text search, per-string filters, column views, lookup and a details page. Sorting uses an allowlist and an ID tie-breaker. SQLite decimal values retain precision as text and have sorting disabled.
- Dashboard, Portal and Focus use temporary circuit-local records under /shell. These previews expose no module HTTP endpoints.
- Identity and Aspire use the signed-in UI host for the page, API and SQLite migration. This keeps the workspace's cookie, antiforgery, account and role checks together. Aspire's separate catalog API remains independent. Start the UI with --migrate against the configured database before production deployment. Development startup applies migrations automatically.
- The sample grants read and write to administrators and members, read to auditors and neither to suspended users. Review Administration/AccessPolicy.cs before deployment. Records are private to the account and deployment scope, including for administrators. Update and delete check the current revision.

## HTTP contract

For Product, use the same-origin base path `/api/modules/product`. Requests require the signed-in account cookie. Mutations require the RequestVerificationToken header from GET /token with its accompanying cookie. Use JSON for create and update. Only include editable fields.

| Method | Relative path | Result |
| --- | --- | --- |
| GET | /?search=pump&field=Category&filter=parts&sort=Name&descending=false&page=1&size=25 | items and totalCount |
| GET | /42 | One authorized record or 404 |
| POST | / | Create |
| PUT | /42?revision=1 | Update |
| DELETE | /42?revision=2 | Delete |

Pages are one-based with a maximum of 100 rows. Successful writes return 204. Invalid requests return 400. Missing authentication returns 401 and insufficient permission returns 403. Stale or unavailable write targets return 409. Search uses SQLite's default case conversion in authenticated starters.

## Visual Studio

Copy Tools/Craft.Entity.zip from the kit to the User item templates location for C#. Restart Visual Studio and choose Add → New Item → Craft module entity. Name it Asset.cs and edit the fields. Run the command above in the integrated terminal using the file's actual path. For a standalone starter you can configure Tools → External Tools with the installed craft.exe, arguments `generate module $(ItemFileName) --entity "$(ItemPath)"` and initial directory `$(ProjectDir)`. Select the entity file before running it. Use the Aspire solution directory when the entity lives in Domain.

## Repository build

The solution builds Craft.Cli alongside the libraries. Normal solution packing excludes the tool from the runtime NuGet feed. Templates/pack.py explicitly packs it into the starter kit. To produce only the tool, run `dotnet pack Tools/Craft.Cli -c Release -p:IsPackable=true -o artifacts/tools`. The kit verifier installs the resulting tool in a temporary directory and compares its output with the checked-in Product and Inventory samples.

## Related records and inventory

Install the kit and create a starter as above. Run these commands at the starter root, including for Aspire.

```sh
craft generate module Inventory --inventory --dry-run
craft generate module Inventory --inventory
dotnet build
```

Open Records → Inventory in the workspace. Create a supplier, warehouse and category. Expand Related Product on the category, choose Add Product, enter a unique SKU and name and select one or more suppliers. Save, then add a StockTransaction from the product. Choose the warehouse and use a unique reference for each movement. A receipt of 10 followed by an issue of -3 leaves 7 on hand. Editing or archiving the receipt cannot make stock negative. Archive removes a row from active lists and lookups. Use Archived only to restore it. Active dependents must be archived or reassigned before their parent. Restoration rechecks references, uniqueness and balances.

### Schema

Copy Tools/Inventory.json from the kit, edit it, then run `craft generate module Purchasing --schema purchasing.json`. For example, this schema creates a vendor with a list of orders and an automatically populated vendor selector on the order form.

```json
[
  { "Name": "Vendor", "Fields": [{ "Name": "Name", "Unique": true }] },
  { "Name": "Purchase", "Fields": [
    { "Name": "Reference", "Unique": true, "Length": 32 },
    { "Name": "Vendor", "Target": "Vendor" },
    { "Name": "Units", "Minimum": 1, "Maximum": 5000 }
  ] }
]
```

- Use 1–32 collections, each with 1–24 fields. Use distinct PascalCase names. The first field is the required text label. Make labels unique to distinguish choices. All fields default to required. Set Required to false to allow blanks.
- Text defaults to 100 characters. Length accepts 1–1024. Unique checks trimmed, nonempty values ignoring case among active records. Either integer bound makes a numeric field. Both bounds are inclusive.
- Target references another collection. Many enables up to 100 distinct choices with a reverse list on each linked parent. Avoid circular required references.
- Optional collection property Balance names a required integer field. It rejects zero movements and negative resulting totals grouped by all required single lookups. This checks current totals only.
- The generated Rules class validates both UI and API changes. Use a trusted Rules.tpl override for additional domain rules.

### Storage and API

Anonymous starters use circuit memory. Identity and Aspire store account-scoped JSON documents and a separate link table with composite foreign keys to both endpoints. Changes, link replacements and revision checks share one SQLite transaction. Created, CreatedBy, Updated, UpdatedBy and Deleted are server-managed. Audit fields capture the latest state. For regulated workflows add an immutable journal.

The authenticated inventory endpoint uses the same cookie and token flow as Product. POST to /api/modules/inventory/ with the RequestVerificationToken header from GET /api/modules/inventory/token. A create request can use this body.

```json
{"action":"save","table":"Category","id":"00000000-0000-0000-0000-000000000000","revision":0,"values":{"Name":"Parts"}}
```

For updates send the current id and revision and the full values dictionary. Values are strings keyed by exact field name. Use canonical lowercase GUIDs for links, comma-separated for Many. For archive or restore use that action with the current table, id and revision and omit values. Success returns the saved row. A validation failure returns 400 and a stale or unavailable target returns 409.

The annotated C# generator remains separate and uses its existing scalar CRUD contract.

### Template customization and regeneration

Copy the files you want to change from Tools/Templates into a trusted directory. Keep their filenames and substitution tokens. Pass `--templates ./overrides` on each generation. Missing files fall back to embedded templates. Overrides produce executable application source. Review them as code.

Commit the generated .craft-files manifest with your sources. Store extensions in separate files. Preview changes with `craft generate module Inventory --inventory --templates ./overrides --regenerate --dry-run` and repeat without --dry-run to write. Dry run validates and lists paths. Regeneration checks the complete generated set, ignoring line ending differences, and refuses missing, edited or linked generated files and migration changes. Other files are left in place. For older modules without a manifest or a conflict, generate in a clean starter and merge manually. Review schema changes against existing data and write explicit upgrade migrations before deployment. Regeneration cannot migrate existing documents.

### Updating a generated module

Use the matching Craft.Cli and Craft.Blazor.Application packages from this kit. Keep the generated .craft-files manifest under version control. Run the preview before writing changes.

```sh
craft generate module Inventory --inventory --regenerate --dry-run
craft generate module Inventory --inventory --regenerate
```

For a custom schema, substitute `--schema Inventory.json` for `--inventory` in both commands. New collections and optional fields are supported. Renames, removals, required additions and changes to existing fields or balance definitions need a separately planned data migration. Preserve archived records and links. Break cycles of required lookups by making at least one lookup in each cycle optional.

Inventory prompts before leaving modified forms. Cancel intentionally discards the current form. The page keeps drafts in memory and stores no recovery copy in the browser. Generated API validation responses use ProblemDetails with a stable code and field errors. On a revision conflict, refresh and reconcile the record before resubmitting.

The craft-schema-v1 header stores the normalized model in .craft-files. The CLI can read an unmodified Milestone 22 Rules.cs initializer on the first regeneration. If the model cannot be verified, generate into an empty starter and compare the sources. Never remove the manifest or edit the embedded schema to bypass a failed check. Custom templates are trusted code and must implement the schema they receive.

For example, a duplicate SKU returns HTTP 400 with code module.duplicate and an errors.Sku array. HTTP 409 returns module.conflict with detail. Craft.HttpServices exposes the code through Response.Problem.Extensions and validation fields through Outcome.Errors. Use the original status for control flow.

### Inventory at scale

In Records → Inventory, filter or sort a collection, then choose Apply filters. The list fetches 20 records at a time. Browse under a related record to filter by its parent. Lookups have independent search and paging and keep selected values visible. The anonymous starters include an optional 45-category example. Their data stays in the current circuit.

Identity and Aspire start with private inventory. In Warehouse access, find your account ID. As a warehouse owner, expand Share on one warehouse, enter the recipient's account ID and choose Read or Adjust. Read shares the product catalogue (SKU and name), this warehouse and its movement history, including audit metadata. Adjust additionally permits new receipts and issues. Share the owner ID with the recipient so they can enter it under Warehouse access. Only the owner can edit, archive, restore or delegate access. Revoke removes the grant on the next operation. Archiving a warehouse also removes its grants. Application and tenant permissions still apply.

For stale edits, compare the current revision with the draft. Load current values discards draft changes. Review my changes on latest reapplies the fields you changed, including any overlapping changes. Review and save explicitly. A concurrent write can cause a new conflict.

**Upgrade from Milestone 23.** Back up SQLite, stop writers and regenerate the related module with the matching CLI. Review the new UpgradeInventoryV2.cs migration, build and run the UI host with `--migrate` before starting the new version. For Aspire, migrate the UI project. Development startup migrates automatically. Use a restored copy to rehearse first. The migration stamps existing documents, including archived records, with version 2. It adds generated columns, indexes and warehouse grants. The previous Create migration stays intact. Older writers cannot write version 2 documents. Restore the backup for an application rollback. The downgrade migration removes grants. A business schema rename still requires a separate data migration.

**API change.** The former unbounded GET now requires a table and returns items, more and labels. Update clients to use `GET /api/modules/inventory/?table=Product&page=1&size=20` and request subsequent pages while more is true. The [CLI guide](https://github.com/sandeepksharma15/Craft_V_11/tree/master/Tools/Craft.Cli) describes the remaining endpoints.

#### Authenticated module API

All paths below are relative to /api/modules/inventory. POST uses the existing cookie and antiforgery header. Include the optional owner account ID in a query or change body only when accessing shared inventory. A grant never bypasses the current account's role or deployment scope.

| Request | Behavior |
| --- | --- |
| GET /?table=Product&search=bolt&sort=Name&descending=true | Case-insensitive search across values and linked labels. Sort by a scalar field with an ID tie-breaker. Use archived=true for archived rows. |
| GET /?table=Product&link=Category&parent={id} | Products related to a category. Use id={id} for a single record. |
| GET /lookup?table=Supplier&search=north&page=1 | Up to 20 active ID and label choices plus more. |
| GET /balances?table=StockTransaction&page=1&size=10 | Current totals grouped by product and warehouse with a label dictionary. |
| POST /grants | JSON fields warehouse (GUID), member (account ID) and permission (read, adjust or revoke). Owner only. Success returns 204. |
| POST / | Save, archive or restore. Supply the expected revision. A conflict returns 409. |

Pages start at 1 and accept sizes 1–100. Queries use SQLite in the authenticated host. Offset pages can shift as data changes. The stock transaction obtains a write lock before validating both affected groups and committing the record and links. A balance check covers the current aggregate, without historical reordering. Stock indexes target the standard product and warehouse keys. Arbitrary substring searches, custom ledgers, deep offsets and uniqueness checks can still scan matching data. Review custom schema and template changes against the warehouse sharing policy.

Run the [large dataset benchmark](../../Templates/benchmark_inventory.py) through the repository's kit verifier with `CRAFT_INVENTORY_BENCHMARK=50000 python3 Templates/verify.py /path/to/kit 11.0.0-preview.24`. Match the version to the kit. The verifier creates an isolated Identity database and requests real authenticated pages, lookup results and balances. Each measurement reports the median of five requests after a warm-up. It excludes seeding and has no hardware-dependent latency threshold.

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

## Enterprise solution

In a craft-enterprise solution run `craft generate module Supplier --dry-run` and inspect the eight target paths. Run again without the flag to create the definition, contracts, application service, repository, API registration, client, module and Razor page. The command accepts the solution root or UI directory. It refuses existing modules and does not regenerate edited code. For a custom layout put a dedicated annotated model in Domain. Use the matching CLI and Enterprise starter from Milestone 28 or later.

```sh
craft generate module Invoice --entity Domain/Invoice.cs --detail Domain/InvoiceLine.cs
craft generate module Invoice --entity Domain/Invoice.cs --detail Domain/InvoiceLine.cs --regenerate --dry-run
```

Omit --detail for a standalone model. Use one direct child collection per master. The child grid and lookup live inside the selected master. Commit the UI module's .craft-files manifest and the generated EF migration. Use separate partial classes for application rules and editor validation. Regeneration protects generated edits and rejects storage layout changes. See the [solution guide](../../Templates/Enterprise/README.md) for permissions, HTTP routes and database deployment.
