# Craft.Cli

Generate editable source for a Craft Blazor starter with the .NET 11 SDK. Install the CLI from the extracted starter kit. Use a local tool manifest for a team project or install the command globally on your development machine.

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

The authenticated inventory endpoint uses the same cookie and token flow as Product. GET /api/modules/inventory/ returns the account's records including archived rows. POST to that path with the RequestVerificationToken header from GET /api/modules/inventory/token. A create request can use this body.

```json
{"action":"save","table":"Category","id":"00000000-0000-0000-0000-000000000000","revision":0,"values":{"Name":"Parts"}}
```

For updates send the current id and revision and the full values dictionary. Values are strings keyed by exact field name. Use canonical lowercase GUIDs for links, comma-separated for Many. For archive or restore use that action with the current table, id and revision and omit values. Success returns the saved row. A validation failure returns 400 and a stale or unavailable target returns 409.

This is a small-workspace reference implementation. The related module reads the entire account snapshot for lists and validation. Benchmark before deployment with large datasets. Use paged queries and indexed database aggregates for high-volume workloads. The annotated C# generator remains separate and uses its existing scalar CRUD contract.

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
