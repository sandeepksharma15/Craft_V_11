# Craft developer portal

From the repository root, run `dotnet run --project Samples/Craft.CSS.Showcase` with the .NET 11 SDK.
Open the printed address and append `/docs`. Existing showcase routes keep their original URLs.
The six generated starters include this portal in Development. In Aspire and Enterprise use the UI address.

| Route | Try this |
| --- | --- |
| /docs | Search for OnMouseEnter, a package name or a generator option. |
| /docs/components | Try a button, badge, progress bar, KPI, switch, grid, numeric mask, rating, sparkline or avatar. Edit its parameters and copy the Razor into an interactive component. |
| /docs/design | Change the palette, typeface and control sizes. Review button text contrast, test dark surfaces and download craft.config.css. |
| /docs/guides | Build a first page, choose a starter, generate Inventory and test stock and permission rules. |
| /docs/infrastructure | Read service registration examples and package-specific checks. Replace illustrative application types with your own. |
| /docs/reference?q=CraftGrid | Filter public components and parameters by name or type. Inspect CLI flags, compatibility and migration steps. |

The component index reads public parameters from the loaded Craft.Blazor.CSS assembly. The examples are curated.
The token browser reads the same-origin Craft.CSS stylesheet and its generated advanced configuration. The downloaded
file contains the chosen overrides. Put it in the app's wwwroot and add this link after Craft.CSS in App.razor.

```html
<link rel="stylesheet" href="craft.config.css" />
```

Copy uses the browser clipboard on HTTPS or localhost. When unavailable, select the code manually. Search runs inside the
Blazor circuit. The portal does not compile user input. Copy only trusted code into your application.

## Maintaining the portal

Edit Samples/Craft.CSS.Showcase/Portal and the two craft-docs assets under wwwroot. Templates/pack.py stages that source
into every app. Templates/Docs.razor.in gates the pages in generated applications. Keep demo-only links behind the
Showcase flag. Include public documentation only since the source and static assets ship with the starter.

The showcase CI job runs .github/scripts/verify-craft-portal.py against the live showcase with Chromium and axe-core.
It checks responsive layouts, search, copy, token export and the generated Razor in an independent project.
Templates/verify.py checks each route and asset against the six published starter applications.
