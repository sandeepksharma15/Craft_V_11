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

The command stages new files in a temporary directory and moves them to Modules/Asset only after generation succeeds. It refuses existing module names. Generated code is yours to edit. Add follow-up migrations for later schema changes. Keep previously applied migrations intact.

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

The solution builds Craft.Cli alongside the libraries. Normal solution packing excludes the tool from the runtime NuGet feed. Templates/pack.py explicitly packs it into the starter kit. To produce only the tool, run `dotnet pack Tools/Craft.Cli -c Release -p:IsPackable=true -o artifacts/tools`. The kit verifier installs the resulting tool in a temporary directory and compares its output with the checked-in Product sample.
