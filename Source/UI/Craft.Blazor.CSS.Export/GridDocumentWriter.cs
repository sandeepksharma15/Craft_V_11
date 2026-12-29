using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Craft.Blazor.CSS.Export;

/// <summary>Writes the grid's display values as literal text. Supply a monospaced TrueType font for additional glyphs.</summary>
public sealed class GridDocumentWriter(ReadOnlyMemory<byte> font = default) : IGridDocumentWriter
{
    public byte[] Write(GridExport data, ExportFormat format) => format switch
    {
        ExportFormat.Excel => Spreadsheet(data),
        ExportFormat.Pdf => Pdf(data),
        ExportFormat.Csv => data.ToCsv(),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private static byte[] Spreadsheet(GridExport data)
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

            using OpenXmlWriter writer = OpenXmlWriter.Create(sheet);
            writer.WriteStartElement(new Worksheet());
            writer.WriteStartElement(new Columns());
            for (int i = 0; i < data.Headers.Length; i++)
            {
                uint index = (uint)i + 1;
                writer.WriteElement(new Column { Min = index, Max = index, Width = 26, CustomWidth = true });
            }
            writer.WriteEndElement();
            writer.WriteStartElement(new SheetData());
            foreach (string[] row in data.Rows.Prepend(data.Headers))
            {
                writer.WriteStartElement(new Row());
                foreach (string value in row)
                {
                    if (value.Length > 32767)
                        throw new InvalidOperationException("A cell exceeds the Excel character limit.");

                    Text text = new(value) { Space = SpaceProcessingModeValues.Preserve };
                    writer.WriteElement(new Cell(new InlineString(text)) { DataType = CellValues.InlineString });
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return output.ToArray();
    }

    private byte[] Pdf(GridExport data)
    {
        using PdfDocumentBuilder document = new();
        var face = font.IsEmpty
            ? document.AddStandard14Font(Standard14Font.Courier)
            : document.AddTrueTypeFont(font);

        double width = Math.Max(842, data.Headers.Length * 110 + 60);
        double columnWidth = (width - 60) / data.Headers.Length;
        int capacity = (int)((columnWidth - 10) / 6);
        PdfPageBuilder page = document.AddPage(width, 595);
        int y = 558;

        void WriteLine(string[] values, int offset)
        {
            for (int i = 0; i < values.Length; i++)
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
            for (int start = 0; start < data.Headers.Max(value => value.Length); start += capacity)
                WriteLine(data.Headers, start);

            page.DrawLine(new PdfPoint(30, y + 6), new PdfPoint(width - 30, y + 6));
            y -= 10;
        }

        Header();
        foreach (string[] row in data.Rows)
        {
            string[] cells = [.. row.Select(value => value.ReplaceLineEndings(" ").Replace('\t', ' '))];
            int length = cells.Max(value => value.Length);
            for (int start = 0; start < Math.Max(1, length); start += capacity)
            {
                if (y < 35)
                {
                    page = document.AddPage(width, 595);
                    y = 558;
                    Header();
                }

                WriteLine(cells, start);
            }

            y -= 5;
        }

        return document.Build();
    }
}
