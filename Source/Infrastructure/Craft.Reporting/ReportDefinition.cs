using System.Globalization;

namespace Craft.Reporting;

public enum ReportAggregate { Count, Sum, Average, Minimum, Maximum }
public enum ReportRowKind { Group, Detail, Summary, Total }

public sealed record ReportColumn<T>(string Label, Func<T, object?> Value, string? Format = null);
public sealed record ReportMeasure<T>(string Label, ReportAggregate Aggregate,
    Func<T, decimal>? Value = null, string? Format = null);

public sealed record ReportCell(string Text, decimal? Number = null);
public sealed record ReportRow(ReportRowKind Kind, IReadOnlyList<ReportCell> Cells);
public sealed record ReportDocument(string Title, IReadOnlyList<string> Headers,
    IReadOnlyList<ReportRow> Rows, int RecordCount);

/// <summary>Build a display snapshot from an already authorized, ordered set of records.</summary>
public sealed class ReportDefinition<T>
{
    private readonly string _title;
    private readonly ReportColumn<T>[] _columns;
    private readonly ReportMeasure<T>[] _measures;

    public ReportDefinition(string title, IEnumerable<ReportColumn<T>> columns,
        IEnumerable<ReportMeasure<T>>? measures = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        _title = title;
        _columns = columns.Take(33).ToArray();
        _measures = measures?.Take(17).ToArray() ?? [];

        if (title.Length > 160 || _columns.Length is < 1 or > 32 || _measures.Length > 16)
            throw new ArgumentException("Use a title up to 160 characters, 1–32 columns and at most 16 measures.");

        foreach (ReportColumn<T> column in _columns)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(column.Label);
            ArgumentNullException.ThrowIfNull(column.Value);
            if (column.Label.Length > 80)
                throw new ArgumentException("Use headings up to 80 characters.", nameof(columns));
        }

        foreach (ReportMeasure<T> measure in _measures)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(measure.Label);
            if (!Enum.IsDefined(measure.Aggregate) || measure.Aggregate != ReportAggregate.Count && measure.Value is null)
                throw new ArgumentException("Supply a numeric selector for each non-count measure.", nameof(measures));
        }
    }

    public ReportDocument Run(IEnumerable<T> source, Func<T, bool>? filter = null,
        Func<T, string>? groupBy = null, CultureInfo? culture = null, int maxRecords = 10000,
        CancellationToken cancellationToken = default)
    {
        if (maxRecords is < 1 or > 10000)
            throw new ArgumentOutOfRangeException(nameof(maxRecords));

        culture ??= CultureInfo.CurrentCulture;
        List<T> records = [];
        List<ReportRow> rows = [];
        int characters = 0;
        cancellationToken.ThrowIfCancellationRequested();
        foreach (T item in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (filter is not null && !filter(item))
                continue;

            if (records.Count == maxRecords)
                throw new InvalidOperationException("Report limit exceeded. Narrow the selection.");

            records.Add(item);
        }

        if (groupBy is null)
            Details(records);
        else
        {
            foreach (IGrouping<string, T> group in records.GroupBy(groupBy, StringComparer.Ordinal))
            {
                Add(ReportRowKind.Group, [new(group.Key ?? "")]);
                Details(group);
                Summarize(group, ReportRowKind.Summary);
            }
        }

        Summarize(records, ReportRowKind.Total);
        return new(_title, Array.AsReadOnly(_columns.Select(column => column.Label).ToArray()),
            rows.AsReadOnly(), records.Count);

        void Add(ReportRowKind kind, ReportCell[] cells)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (ReportCell cell in cells)
            {
                if (cell.Text.Length > 32767 || (characters += cell.Text.Length) > 2_000_000)
                    throw new InvalidOperationException("Report text limit exceeded.");
            }

            if (rows.Count >= 50000)
                throw new InvalidOperationException("Too many report rows. Reduce the number of groups.");

            rows.Add(new(kind, Array.AsReadOnly(cells)));
        }

        ReportCell Cell(object? value, string? format)
        {
            string text = value is IFormattable formatted
                ? formatted.ToString(format, culture) : value?.ToString() ?? "";
            decimal? number = value is decimal or int or long or short or byte
                ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : null;
            return new(text, number);
        }

        void Details(IEnumerable<T> items)
        {
            foreach (T item in items)
                Add(ReportRowKind.Detail, [.. _columns.Select(column => Cell(column.Value(item), column.Format))]);
        }

        void Summarize(IEnumerable<T> items, ReportRowKind kind)
        {
            foreach (ReportMeasure<T> measure in _measures)
            {
                cancellationToken.ThrowIfCancellationRequested();
                decimal? result = measure.Aggregate switch
                {
                    ReportAggregate.Count => items.Count(),
                    ReportAggregate.Sum => items.Sum(measure.Value!),
                    ReportAggregate.Average => items.Select(item => (decimal?)measure.Value!(item)).Average(),
                    ReportAggregate.Minimum => items.Select(item => (decimal?)measure.Value!(item)).Min(),
                    ReportAggregate.Maximum => items.Select(item => (decimal?)measure.Value!(item)).Max(),
                    _ => throw new InvalidOperationException()
                };
                string label = kind == ReportRowKind.Total ? $"Total - {measure.Label}" : measure.Label;
                ReportCell value = Cell(result, measure.Format);
                Add(kind, _columns.Length == 1 ? [new($"{label}  {value.Text}")] : [new(label), value]);
            }
        }
    }
}
