using Craft.Reporting;

namespace Craft.Blazor.CSS.Export;

/// <summary>Write the grid's display values as literal text.</summary>
public sealed class GridDocumentWriter(ReadOnlyMemory<byte> font = default) : IGridDocumentWriter
{
    public byte[] Write(GridExport data, ExportFormat format)
    {
        if (format == ExportFormat.Csv)
            return data.ToCsv();

        ReportFormat target = format switch
        {
            ExportFormat.Excel => ReportFormat.Excel,
            ExportFormat.Pdf => ReportFormat.Pdf,
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        ReportRow[] rows = [.. data.Rows.Select(row =>
            new ReportRow(ReportRowKind.Detail, row.Select(value => new ReportCell(value)).ToArray()))];
        var document = new ReportDocument("", data.Headers, rows, rows.Length);
        return new ReportWriter(font).Write(document, target).Content;
    }
}
