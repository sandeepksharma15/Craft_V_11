using Craft.Core.Pagination;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace Craft.Blazor.CSS;

public partial class CraftGrid<TEntity>
{
    private IEqualityComparer<TEntity>? _rowComparer;
    private IEqualityComparer<TEntity> RowComparer => _rowComparer ??= EqualityComparer<TEntity>.Create(
        (left, right) => ReferenceEquals(left, right) || left is not null && right is not null && Equals(Key(left), Key(right)),
        row => Key(row).GetHashCode());

    private bool RemoteScroll => Virtualize && !EnablePagination && Provider is not null;

    private async ValueTask<ItemsProviderResult<TEntity>> FetchWindowAsync(ItemsProviderRequest window)
    {
        GridRequest request = _request!;
        Page<TEntity> first = _result!;
        GridProvider<TEntity> provider = Provider!;
        CancellationToken token = window.CancellationToken;

        try
        {
            int count = checked((int)first.Pagination.TotalCount);
            int needed = Math.Min(window.Count, count - window.StartIndex);
            List<TEntity> rows = [];
            while (rows.Count < needed)
            {
                token.ThrowIfCancellationRequested();
                int offset = window.StartIndex + rows.Count;
                long number = offset / request.PageSize + 1L;
                Page<TEntity> page = number == 1 ? first : await provider(request with { Page = number }, token);
                token.ThrowIfCancellationRequested();

                if (_disposed || !ReferenceEquals(request, _request))
                    return new([], 0);

                if (page.Pagination.CurrentPage != number || page.Pagination.PageSize != request.PageSize
                    || page.Pagination.TotalCount != count || page.Items.Count != page.Pagination.To - page.Pagination.From + 1)
                    throw new InvalidOperationException("The virtual data changed. Refresh to reload the grid.");

                rows.AddRange(page.Items.Skip(offset % request.PageSize).Take(needed - rows.Count));
            }

            return new(rows, count);
        }
        catch (Exception) when (token.IsCancellationRequested || _disposed || !ReferenceEquals(request, _request))
        {
            return new([], 0);
        }
        catch (Exception error)
        {
            _failed = true;
            await OnLoadError.InvokeAsync(error);
            await InvokeAsync(StateHasChanged);
            return new([], 0);
        }
    }
}
