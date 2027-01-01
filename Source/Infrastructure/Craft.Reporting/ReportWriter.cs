using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using System.Globalization;
using System.Net;
using System.Text;

namespace Craft.Reporting;

public enum ReportFormat { Pdf, Excel, Html }

public sealed record ReportFile(byte[] Content, string ContentType, string Extension);

public sealed class ReportWriter(ReadOnlyMemory<byte> font = default)
{
    public ReportFile Write(ReportDocument data, ReportFormat format, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (data.Headers.Count == 0 || data.Rows.Any(row => row.Cells.Count == 0 || row.Cells.Count > data.Headers.Count))
            throw new ArgumentException("A report needs columns and matching rows.", nameof(data));

        return format switch
        {
            ReportFormat.Excel => new(Spreadsheet(data, cancellationToken),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx"),
            ReportFormat.Pdf => new(Pdf(data, cancellationToken), "application/pdf", "pdf"),
            ReportFormat.Html => new(Html(data, cancellationToken), "text/html;charset=utf-8", "html"),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
    }

    private static byte[] Html(ReportDocument data, CancellationToken token)
    {
        static string Escape(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder("""
            <!doctype html><html><head><meta charset="utf-8">
            <style>
            @page { size: landscape; margin: 15mm }
            body { font: 11pt system-ui,sans-serif; color: #18313b; margin: 2rem }
            table { width: 100%; border-collapse: collapse; text-align: start }
            caption { text-align: start; font-weight: 700; font-size: 18pt; margin-bottom: 1rem }
            th,td { padding: .5rem; border-bottom: 1px solid #c5d2d7; overflow-wrap: anywhere; text-align: start }
            thead,.Group { background: #e2f2f1; color: #164e50 }
            .Summary,.Total { font-weight: bold }
            .Total { border-top: 2px solid #164e50 }
            tr { break-inside: avoid }
            .Group { break-after: avoid }
            @media print { body { margin: 0 } thead { display: table-header-group } }
            </style>
            """);
        html.Append("<title>").Append(Escape(data.Title)).Append("</title></head><body><table><caption dir=auto>")
            .Append(Escape(data.Title)).Append("</caption><thead><tr>");
        foreach (string heading in data.Headers)
            html.Append("<th scope=col dir=auto>").Append(Escape(heading)).Append("</th>");

        html.Append("</tr></thead><tbody>");
        foreach (ReportRow row in data.Rows)
        {
            token.ThrowIfCancellationRequested();
            html.Append("<tr class=").Append(row.Kind).Append('>');
            if (row.Kind == ReportRowKind.Group)
                html.Append("<th colspan=").Append(data.Headers.Count).Append(" dir=auto>")
                    .Append(Escape(row.Cells[0].Text)).Append("</th>");
            else
            {
                for (int index = 0; index < data.Headers.Count; index++)
                {
                    string value = index < row.Cells.Count ? row.Cells[index].Text : "";
                    html.Append("<td dir=auto>").Append(Escape(value)).Append("</td>");
                }
            }
            html.Append("</tr>");
        }
        return Encoding.UTF8.GetBytes(html.Append("</tbody></table></body></html>").ToString());
    }

    private static IEnumerable<(IReadOnlyList<ReportCell> Cells, uint Style)> SheetRows(ReportDocument data)
    {
        if (data.Title.Length > 0)
            yield return ([new(data.Title)], 1);

        yield return (data.Headers.Select(label => new ReportCell(label)).ToArray(), 1);
        foreach (ReportRow row in data.Rows)
            yield return (row.Cells, row.Kind == ReportRowKind.Detail ? 0u : 1u);
    }

    private static byte[] Spreadsheet(ReportDocument data, CancellationToken token)
    {
        using MemoryStream output = new();

        using (SpreadsheetDocument document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook))
        {
            WorkbookPart workbook = document.AddWorkbookPart();
            WorksheetPart sheet = workbook.AddNewPart<WorksheetPart>();
            workbook.Workbook = new Workbook(new Sheets(new Sheet
            {
                Id = workbook.GetIdOfPart(sheet),
                SheetId = 1,
                Name = "Records"
            }));

            WorkbookStylesPart styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font(), new Font(new Bold(), new Color { Rgb = "FF164E50" })),
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
                    new Fill(new PatternFill { PatternType = PatternValues.Gray125 })),
                new Borders(new Border()),
                new CellStyleFormats(new CellFormat()),
                new CellFormats(new CellFormat(), new CellFormat { FontId = 1, ApplyFont = true }),
                new CellStyles(new CellStyle { Name = "Normal", FormatId = 0, BuiltinId = 0 }));

            using OpenXmlWriter writer = OpenXmlWriter.Create(sheet);
            writer.WriteStartElement(new Worksheet());
            writer.WriteStartElement(new Columns());
            for (int i = 0; i < data.Headers.Count; i++)
            {
                uint index = (uint)i + 1;
                writer.WriteElement(new Column { Min = index, Max = index, Width = 26, CustomWidth = true });
            }
            writer.WriteEndElement();
            writer.WriteStartElement(new SheetData());
            foreach ((IReadOnlyList<ReportCell> row, uint style) in SheetRows(data))
            {
                token.ThrowIfCancellationRequested();
                writer.WriteStartElement(new Row());
                foreach (ReportCell cell in row)
                {
                    if (cell.Number is decimal number && number.ToString("G29", CultureInfo.InvariantCulture)
                        .Count(char.IsAsciiDigit) <= 15)
                    {
                        writer.WriteElement(new Cell { StyleIndex = style, CellValue = new CellValue(number), DataType = CellValues.Number });
                        continue;
                    }

                    string value = cell.Text;
                    if (value.Length > 32767)
                        throw new InvalidOperationException("A cell exceeds the Excel character limit.");

                    Text text = new(value) { Space = SpaceProcessingModeValues.Preserve };
                    writer.WriteElement(new Cell(new InlineString(text)) { StyleIndex = style, DataType = CellValues.InlineString });
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return output.ToArray();
    }

    private byte[] Pdf(ReportDocument data, CancellationToken token)
    {
        using PdfDocumentBuilder document = new();
        var face = font.IsEmpty
            ? document.AddStandard14Font(Standard14Font.Courier)
            : document.AddTrueTypeFont(font);

        double width = Math.Max(842, data.Headers.Count * 110 + 60);
        double columnWidth = (width - 60) / data.Headers.Count;
        int capacity = (int)((columnWidth - 10) / 6);
        PdfPageBuilder page = document.AddPage(width, 595);
        int y = 558;

        void WriteLine(IReadOnlyList<string> values, int offset)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (offset >= values[i].Length)
                    continue;

                string line = values[i].Substring(offset, Math.Min(capacity, values[i].Length - offset));
                page.AddText(line, 9, new PdfPoint(30 + i * columnWidth, y), face);
            }

            y -= 12;
        }

        void Header()
        {
            if (data.Title.Length > 0)
            {
                string title = data.Title.ReplaceLineEndings(" ");
                for (int offset = 0; offset < title.Length; offset += 95)
                {
                    page.AddText(title.Substring(offset, Math.Min(95, title.Length - offset)), 12, new PdfPoint(30, y), face);
                    y -= 18;
                }
            }

            for (int start = 0; start < data.Headers.Max(value => value.Length); start += capacity)
                WriteLine(data.Headers, start);

            page.DrawLine(new PdfPoint(30, y + 6), new PdfPoint(width - 30, y + 6));
            y -= 10;
        }

        Header();
        foreach (ReportRow row in data.Rows)
        {
            token.ThrowIfCancellationRequested();
            string[] cells = [.. row.Cells.Select(value => value.Text.ReplaceLineEndings(" ").Replace('\t', ' '))];
            int length = cells.Max(value => value.Length);
            for (int start = 0; start < Math.Max(1, length); start += capacity)
            {
                if (y < 35)
                {
                    page = document.AddPage(width, 595);
                    y = 558;
                    Header();
                }

                if (start == 0 && row.Kind is ReportRowKind.Group or ReportRowKind.Total)
                {
                    page.DrawLine(new PdfPoint(30, y + 10), new PdfPoint(width - 30, y + 10));
                    y -= 4;
                }

                WriteLine(cells, start);
            }

            y -= 5;
        }

        return document.Build();
    }
}
