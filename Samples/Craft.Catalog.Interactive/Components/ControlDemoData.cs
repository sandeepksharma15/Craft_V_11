using Craft.Core.Pagination;
using Craft.Core.Results;
using Craft.QuerySpec;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;

namespace Craft.Catalog.Interactive.Components;

public sealed record ControlDemoItem(int Id, string Name);

public sealed class ControlDemoInput
{
    [Required]
    public string Name { get; set; } = string.Empty;
}

// Deliberately isolated, per-component fixture: no network, production data or authorization bypass.
internal sealed class ControlDemoHandler : HttpMessageHandler
{
    private readonly List<ControlDemoItem> _items = [new(1, "Alpha"), new(2, "Beta"), new(3, "Gamma")];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/items/query")
        {
            QueryRequest query = (await request.Content!.ReadFromJsonAsync<QueryRequest>(cancellationToken))!;
            QueryPolicy<ControlDemoItem> policy = new QueryPolicy<ControlDemoItem>()
                .Allow(nameof(ControlDemoItem.Name), item => item.Name, true, FilterOperator.Contains);
            Result<Query<ControlDemoItem>> result = policy.Build(query);
            if (result.IsFailure) return new(HttpStatusCode.BadRequest);
            IQueryable<ControlDemoItem> filtered = result.Value.ApplyFilters(_items.AsQueryable());
            PageInfo info = new(query.Page, query.PageSize, filtered.LongCount());
            ControlDemoItem[] items = result.Value.ApplyOrdering(filtered, item => item.Id)
                .Skip((int)info.Offset).Take(info.PageSize).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new Page<ControlDemoItem>(items, info)) };
        }

        if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/items")
        {
            ControlDemoInput input = (await request.Content!.ReadFromJsonAsync<ControlDemoInput>(cancellationToken))!;
            if (string.IsNullOrWhiteSpace(input.Name)) return new(HttpStatusCode.BadRequest);
            ControlDemoItem item = new(_items.Count + 1, input.Name);
            _items.Add(item);
            return new(HttpStatusCode.Created) { Content = JsonContent.Create(item) };
        }

        return new(HttpStatusCode.NotFound);
    }
}
