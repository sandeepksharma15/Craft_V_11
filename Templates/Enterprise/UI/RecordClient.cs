using System.Security.Claims;
using Contracts;
using Craft.Blazor.CSS;
using Craft.Core.Pagination;
using Microsoft.AspNetCore.WebUtilities;

namespace CraftDesk;

internal abstract class RecordClient<TDto, TDraft>(CatalogClient api, string module) where TDraft : class, ICreateDraft
{
    private string PathFor(long? parentId) => "api/modules/" + module +
        (parentId.HasValue ? $"/{parentId}/details" : "");

    public async Task<Page<TDto>> ListAsync(ClaimsPrincipal user, GridRequest request, CancellationToken token, long? parentId = null)
    {
        if (request.Sort.Count > 1 || request.Conditions.Count != 0 ||
            request.Filters.Keys.Any(key => key is not ("Name" or "Category")))
            throw new ArgumentException("Unsupported filters or sorting.");

        GridSort? sort = request.Sort.FirstOrDefault();
        string url = QueryHelpers.AddQueryString(PathFor(parentId), new Dictionary<string, string?>
        {
            ["page"] = request.Page.ToString(),
            ["size"] = request.PageSize.ToString(),
            ["search"] = request.Search,
            ["name"] = request.Filters.GetValueOrDefault("Name"),
            ["category"] = request.Filters.GetValueOrDefault("Category"),
            ["sort"] = sort?.Field,
            ["descending"] = sort?.Descending.ToString()
        });
        using var message = new HttpRequestMessage(HttpMethod.Get, url);
        using HttpResponseMessage response = await api.SendAsync(user, module + ".read", message, token);
        response.EnsureSuccessStatusCode();
        RecordPage<TDto> page = await response.Content.ReadFromJsonAsync<RecordPage<TDto>>(token)
            ?? throw new InvalidDataException();
        return new(page.Items, new PageInfo(request.Page, request.PageSize, page.Total));
    }

    public Task<WriteResult> SaveAsync(ClaimsPrincipal user, long id, long revision, TDraft? draft, CancellationToken token, long? parentId = null)
    {
        string path = PathFor(parentId);
        HttpMethod method = draft is null ? HttpMethod.Delete : id == 0 ? HttpMethod.Post : HttpMethod.Put;
        return WriteResult.SendAsync(async () =>
        {
            using var message = new HttpRequestMessage(method, id == 0 ? path : $"{path}/{id}?revision={revision}");
            if (id == 0 && draft is not null)
                message.Headers.Add("Idempotency-Key", draft.RequestKey.ToString("D"));

            if (draft is not null)
                message.Content = JsonContent.Create(draft);

            return await api.SendAsync(user, module + ".write", message, token);
        }, token);
    }
}
