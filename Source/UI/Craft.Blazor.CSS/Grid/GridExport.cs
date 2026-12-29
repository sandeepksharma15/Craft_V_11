using System.Text;

namespace Craft.Blazor.CSS;

public enum ExportScope { All, Page, Selected }

public sealed record GridExport(string[] Headers, IReadOnlyList<string[]> Rows)
{
    public byte[] ToCsv()
    {
        using MemoryStream output = new();
        using StreamWriter writer = new(output, new UTF8Encoding(true), leaveOpen: true);
        writer.NewLine = "\r\n";
        writer.WriteLine(string.Join(',', Headers.Select(Quote)));

        foreach (string[] row in Rows)
            writer.WriteLine(string.Join(',', row.Select(Quote)));

        writer.Flush();
        return output.ToArray();
    }

    private static string Quote(string value)
    {
        // Spreadsheet readers can evaluate a quoted CSV cell as a formula.
        if (value.TrimStart().FirstOrDefault() is '=' or '+' or '-' or '@' || value.StartsWith('\t') || value.StartsWith('\r'))
            value = "'" + value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}

public interface IGridDocumentWriter
{
    byte[] Write(GridExport data, ExportFormat format);
}
