using System.Security.Claims;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using DomainRow = global::CraftModules.Product.Product;

namespace CraftModules.Product;

internal sealed class ProductService
{
    private readonly Dictionary<long, DomainRow> _items = [];
    private long _lastId;

    public Task<Page<ProductDto>> ListAsync(ClaimsPrincipal user, GridRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IQueryable<ProductDto> source = _items.Values.Select(row =>
            new ProductDto(row.Id, row.Revision, row.Name, row.Category, row.UnitPrice, row.Active)).AsQueryable();
        IQueryable<ProductDto> filtered = ProductQuery.Filter(source, request);
        var page = new PageInfo(request.Page, request.PageSize, filtered.LongCount());
        return Task.FromResult(new Page<ProductDto>(ProductQuery.Window(filtered, request, page).ToArray(), page));
    }

    public Task<bool> SaveAsync(ClaimsPrincipal user, long id, long revision, ProductDraft? draft, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (draft is not null && !draft.Valid())
            return Task.FromResult(false);

        if (id == 0 && revision == 0 && draft is not null)
            id = ++_lastId;
        else if (!_items.TryGetValue(id, out DomainRow? current) || current.Revision != revision)
            return Task.FromResult(false);

        if (draft is null)
            _items.Remove(id);
        else
            _items[id] = draft.ToEntity(id, revision + 1);

        return Task.FromResult(true);
    }
}
