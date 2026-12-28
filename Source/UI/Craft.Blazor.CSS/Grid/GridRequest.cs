using Craft.Core.Pagination;

namespace Craft.Blazor.CSS;

public enum GridSortDirection { Ascending, Descending }
public enum ExportFormat { Csv }
public enum CardFieldType { Field, Id, Title, SubTitle }
public enum Alignment { Start, Center, End }

public sealed record GridSort(string Field, bool Descending);

public sealed record GridRequest(long Page, int PageSize, string Search, IReadOnlyList<string> SearchFields,
    IReadOnlyDictionary<string, string> Filters, IReadOnlyList<GridSort> Sort);

public delegate Task<Page<TEntity>> GridProvider<TEntity>(GridRequest request, CancellationToken cancellationToken);
