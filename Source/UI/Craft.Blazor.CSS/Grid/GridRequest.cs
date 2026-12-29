using Craft.Core.Pagination;

namespace Craft.Blazor.CSS;

public enum GridSortDirection { Ascending, Descending }
public enum ExportFormat { Csv, Excel, Pdf }
public enum CardFieldType { Field, Id, Title, SubTitle }
public enum Alignment { Start, Center, End }

public sealed record GridSort(string Field, bool Descending);

public sealed record GridRequest(long Page, int PageSize, string Search, IReadOnlyList<string> SearchFields,
    IReadOnlyDictionary<string, string> Filters, IReadOnlyList<GridSort> Sort)
{
    public IReadOnlyList<GridCondition> Conditions { get; init; } = [];
    public bool MatchAny { get; init; }
}

public delegate Task<Page<TEntity>> GridProvider<TEntity>(GridRequest request, CancellationToken cancellationToken);
