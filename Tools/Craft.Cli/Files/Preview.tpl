using System.Security.Claims;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using DomainRow = global::__Namespace__.__Entity__;

namespace CraftModules.__Entity__;

internal sealed class __Entity__Service
{
    private readonly Dictionary<long, DomainRow> _items = [];
    private long _lastId;

    public Task<Page<__Entity__Dto>> ListAsync(ClaimsPrincipal user, GridRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IQueryable<__Entity__Dto> source = _items.Values.Select(row =>
            new __Entity__Dto(row.Id, row.Revision, __Values__)).AsQueryable();
        IQueryable<__Entity__Dto> filtered = __Entity__Query.Filter(source, request);
        var page = new PageInfo(request.Page, request.PageSize, filtered.LongCount());
        return Task.FromResult(new Page<__Entity__Dto>(__Entity__Query.Window(filtered, request, page).ToArray(), page));
    }

    public Task<bool> SaveAsync(ClaimsPrincipal user, long id, long revision, __Entity__Draft? draft, CancellationToken token)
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
