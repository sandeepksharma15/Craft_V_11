# Craft.Reporting

Build bounded, reusable reports over trusted, ordered .NET data. The reporting package uses Open XML and PdfPig and has no Blazor, database, job or email dependency.

```csharp
using Craft.Reporting;
using System.Globalization;

var report = new ReportDefinition<Sale>("Regional sales",
    [new("Region", row => row.Region), new("Amount", row => row.Amount, "N2")],
    [new("Orders", ReportAggregate.Count), new("Revenue", ReportAggregate.Sum, row => row.Amount, "N2")]);

ReportDocument snapshot = report.Run(authorizedSales, filter: row => row.Amount > 0,
    groupBy: row => row.Region, culture: CultureInfo.GetCultureInfo("en-US"),
    maxRecords: 500, cancellationToken: token);
ReportFile download = new ReportWriter().Write(snapshot, ReportFormat.Excel, token);
```

- Authorize on every request, including exports. Apply tenant and account constraints before querying, filter large sources in the database and request one record beyond your limit to detect overflow. Run applies its optional predicate before the record limit. Input order and first group occurrence determine output order. Group labels use ordinal equality.
- Measures support Count, Sum, Average, Minimum and Maximum. Each group has subtotals. Grand totals are computed over matching records. Empty sets have zero count and sum and blank average and extrema. Supply deterministic selectors and stable data during generation.
- Use 1–32 columns, up to 16 measures, 10,000 input matches, 50,000 output rows, 32,767 characters per cell and two million characters across row values. Narrow the selection when a limit is exceeded. Exports are buffered in memory. Bound concurrent work and use smaller limits for interactive pages.
- Excel cells use literal text for strings including formula-like input. Decimal and common integral values within 15 digits use numeric cells. Excel displays raw numbers in its own locale. Use strings for identifiers or exact display formats. PDF and HTML use formatted display values.
- PDF repeats headings on each page. The default Courier font has limited coverage. Supply a licensed monospaced TrueType font to ReportWriter for additional glyphs. For complex scripts or printing to a fixed paper size, open the HTML layout in a browser and print. HTML encodes labels and data, with no scripts or remote dependencies.
- See Craft.Reporting.Jobs for optional scheduled delivery. The starters demonstrate an account-scoped report in Work orders.
