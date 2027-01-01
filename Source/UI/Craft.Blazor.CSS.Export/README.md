# Craft.Blazor.CSS.Export

Optional document writers for Craft.Blazor.CSS. This adapter uses Craft.Reporting to add Open XML and PdfPig only to hosts that need document exports. The core grid can download CSV independently.

```razor
@using Craft.Blazor.CSS
@using Craft.Blazor.CSS.Export

<CraftGrid TEntity="RoleDto" Items="Roles" Title="Roles"
           AllowExport DocumentWriter="Writer" ExportFileName="roles">
    <CraftGridColumn PropertyExpression="row => row.Name" />
    <CraftGridColumn PropertyExpression="row => row.Email" Exportable="false" />
</CraftGrid>

@code {
    private static readonly GridDocumentWriter Writer = new();
}
```

Use the host's RoleDto and Roles collection. Set up the Craft.CSS static assets as described in the grid package. Blazor loads the download module on demand.

Excel cells contain literal display text, including numeric and date formatting. PDF uses landscape pages, wraps long cells and repeats the column headers on each page. The built-in Courier font has limited character coverage. Supply licensed monospaced TrueType font bytes to the GridDocumentWriter constructor for additional glyphs. For specialized typography or a custom workbook, implement IGridDocumentWriter or handle OnExport in the host.
