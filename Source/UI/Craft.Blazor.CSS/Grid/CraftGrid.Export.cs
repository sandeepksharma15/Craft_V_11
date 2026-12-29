using Craft.Core.Pagination;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    #region Fields

    private CancellationTokenSource? _exporting;
    private ExportFormat _format;
    private ExportScope _scope;
    private string? _exportMessage;

    #endregion

    #region Properties

    [Parameter] public IGridDocumentWriter? DocumentWriter { get; set; }
    [Parameter] public string ExportFileName { get; set; } = "records";
    [Parameter] public int MaxExportRows { get; set; } = 10000;
    [Parameter] public EventCallback<Exception> OnExportError { get; set; }

    private IEnumerable<CraftGridColumn<TEntity>> ExportColumns
        => _visible.Where(c => c.Exportable && (c.PropertyExpression is not null || c.ExportValue is not null));

    #endregion

    #region Methods

    public async Task<GridExport> GetExportAsync(ExportScope scope, CancellationToken cancellationToken = default)
    {
        if (RemoteScroll && scope == ExportScope.Page)
            throw new InvalidOperationException("Remote scrolling has no current page.");

        if (!AllowExport || _request is null || _result is null)
            throw new InvalidOperationException("Load the grid and enable exports first.");

        cancellationToken.ThrowIfCancellationRequested();
        GridRequest request = _request;
        Page<TEntity> current = _result;
        GridProvider<TEntity>? provider = Provider;
        CraftGridColumn<TEntity>[] columns = [.. ExportColumns];
        string[] keys = [.. columns.Select(c => c.Key)];
        HashSet<object> selected = [.. _selected];
        List<string[]> rows = [];

        if (columns.Length == 0)
            throw new InvalidOperationException("There are no exportable columns.");

        if ((scope == ExportScope.Page ? current.Items.Count : TotalCount) > MaxExportRows)
            throw new InvalidOperationException("The requested export exceeds the row limit.");

        void Append(IEnumerable<TEntity> items)
        {
            foreach (TEntity item in items)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (scope != ExportScope.Selected || selected.Contains(Key(item)))
                    rows.Add([.. columns.Select(c => c.ExportValue?.Invoke(item) ?? c.Text(item))]);
            }
        }

        if (scope == ExportScope.Page)
            Append(current.Items);
        else if (provider is null)
            Append(GetLocalPage(request with { Page = 1, PageSize = Math.Max(1, (int)TotalCount) }).Items);
        else
        {
            for (long number = 1; number <= current.Pagination.TotalPages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Page<TEntity> page = await provider(request with { Page = number }, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();

                if (_disposed || !AllowExport || !keys.SequenceEqual(ExportColumns.Select(c => c.Key))
                    || !ReferenceEquals(current, _result) || page.Pagination.TotalCount != current.Pagination.TotalCount
                    || page.Pagination.CurrentPage != number || page.Pagination.PageSize != request.PageSize
                    || page.Items.Count != page.Pagination.To - page.Pagination.From + 1)
                    throw new InvalidOperationException("Data changed while exporting. Refresh and try again.");

                Append(page.Items);
            }
        }

        return new GridExport([.. columns.Select(c => c.Heading)], rows);
    }

    private async Task DownloadAsync()
    {
        if (_exporting is not null)
            return;

        if (OnExport.HasDelegate)
        {
            await OnExport.InvokeAsync(_format);
            return;
        }

        if ((_scope == ExportScope.Page ? _result?.Items.Count : TotalCount) > MaxExportRows)
        {
            _exportMessage = $"This export would scan more than {MaxExportRows} rows. Filter the grid or export the current page.";
            return;
        }

        using CancellationTokenSource operation = new();
        _exporting = operation;
        _exportMessage = null;
        try
        {
            GridExport data = await GetExportAsync(_scope, operation.Token);
            if (data.Rows.Count == 0)
            {
                _exportMessage = "No matching rows to export.";
                return;
            }

            (string extension, string mime) = _format switch
            {
                ExportFormat.Excel => ("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
                ExportFormat.Pdf => ("pdf", "application/pdf"),
                _ => ("csv", "text/csv;charset=utf-8")
            };
            operation.Token.ThrowIfCancellationRequested();
            byte[] bytes = _format == ExportFormat.Csv ? data.ToCsv() : DocumentWriter!.Write(data, _format);
            using DotNetStreamReference stream = new(new MemoryStream(bytes, writable: false));
            await using IJSObjectReference module = await JS.InvokeAsync<IJSObjectReference>(
                "import", operation.Token, "./_content/Craft.Blazor.CSS/grid.js");
            operation.Token.ThrowIfCancellationRequested();
            await module.InvokeVoidAsync("download", $"{ExportFileName}.{extension}", mime, stream);
            _exportMessage = $"Exported {data.Rows.Count} rows.";
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            _exportMessage = "Export canceled.";
        }
        catch (Exception error)
        {
            _exportMessage = "Export failed. Refresh or narrow the results and try again.";
            await OnExportError.InvokeAsync(error);
        }
        finally
        {
            _exporting = null;
        }
    }

    #endregion
}
