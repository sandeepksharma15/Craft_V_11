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

    private static int[] ColumnSizes(ReportDocument data)
    {
        int[] sizes = data.Headers.Select(header => Math.Clamp(header.Length, 14, 48)).ToArray();
        foreach (ReportRow row in data.Rows)
        {
            for (int i = 0; i < row.Cells.Count; i++)
                sizes[i] = Math.Clamp(row.Cells[i].Text.Length, sizes[i], 48);
        }
        return sizes;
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
            int[] sizes = ColumnSizes(data);
            for (int i = 0; i < data.Headers.Count; i++)
            {
                uint index = (uint)i + 1;
                writer.WriteElement(new Column { Min = index, Max = index, Width = sizes[i] + 4, CustomWidth = true });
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

        int[] sizes = ColumnSizes(data);
        double[] positions = new double[sizes.Length];
        double width = 60;
        for (int index = 0; index < sizes.Length; index++)
        {
            positions[index] = width - 30;
            width += sizes[index] * 6 + 16;
        }

        width = Math.Max(width, 842);
        PdfPageBuilder page = document.AddPage(width, 595);
        int y = 558;

        void WriteLine(string[][] columns, int line)
        {
            for (int index = 0; index < columns.Length; index++)
            {
                if (columns[index].Length > line && columns[index][line].Length > 0)
                    page.AddText(columns[index][line], 9, new PdfPoint(positions[index], y), face);
            }

            y -= 12;
        }

        string[][] headings = data.Headers.Select((text, index) => Wrap(text, sizes[index])).ToArray();
        int headingLines = headings.Max(lines => lines.Length);
        if (headingLines > 20 || data.Title.Length > 160)
            throw new InvalidOperationException("Shorten the title or headings for PDF output.");

        void Header()
        {
            foreach (string line in Wrap(data.Title, 95))
            {
                page.AddText(line, 12, new PdfPoint(30, y), face);
                y -= 18;
            }

            for (int line = 0; line < headingLines; line++)
                WriteLine(headings, line);

            page.DrawLine(new PdfPoint(30, y + 6), new PdfPoint(width - 30, y + 6));
            y -= 10;
        }

        Header();
        foreach (ReportRow row in data.Rows)
        {
            token.ThrowIfCancellationRequested();
            string[][] cells = row.Cells.Select((cell, index) => Wrap(cell.Text, sizes[index])).ToArray();
            int lineCount = Math.Max(1, cells.Max(lines => lines.Length));
            for (int line = 0; line < lineCount; line++)
            {
                if (y < 35)
                {
                    page = document.AddPage(width, 595);
                    y = 558;
                    Header();
                }

                if (line == 0 && row.Kind is ReportRowKind.Group or ReportRowKind.Total)
                {
                    page.DrawLine(new PdfPoint(30, y + 10), new PdfPoint(width - 30, y + 10));
                    y -= 4;
                }

                WriteLine(cells, line);
            }

            y -= 5;
        }

        return document.Build();
    }

    private static string[] Wrap(string value, int capacity)
    {
        string text = value.ReplaceLineEndings(" ").Replace('\t', ' ');
        List<string> lines = [];
        int offset = 0;
        while (offset < text.Length)
        {
            int end = Math.Min(text.Length, offset + capacity);
            if (end < text.Length)
            {
                int space = text.LastIndexOf(' ', end, capacity);
                if (space > offset)
                    end = space;
                else if (char.IsHighSurrogate(text[end - 1]))
                    end--;
            }

            lines.Add(text[offset..end]);
            offset = end;
            if (offset < text.Length && text[offset] == ' ')
                offset++;
        }

        return lines.ToArray();
    }
}
