using Bunit;
using Craft.Core.Pagination;
using Craft.Core.Results;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.QuerySpec;
using Row = Craft.Blazor.CSS.Tests.GridFixture.Record;

namespace Craft.Blazor.CSS.Tests;

public sealed class HttpGridTests : BunitContext
{
    [Fact]
    public void Search_RebuildsTheRequestAndPreservesCustomFilters()
    {
        var service = new PeopleService();
        var grid = Render<QueryFixture>(p => p.Add(f => f.Service, service));
        Assert.Single(service.Queries);
        grid.Find("input[type=search]").Change("Alex");
        Assert.Equal(2, service.Queries.Count);
        FilterGroup filter = service.Queries.Last().Filter!;
        Assert.Equal("Active", Assert.Single(filter.Filters).Field);
        Assert.Equal("Name", Assert.Single(Assert.Single(filter.Groups).Filters).Field);
        Assert.Contains("Alex", grid.Find("tbody").TextContent);
    }

    private sealed class PeopleService : IHttpQueryService<Row>
    {
        public List<QueryRequest> Queries { get; } = [];

        public Task<HttpResult<Page<Row>>> SearchAsync(QueryRequest request, CancellationToken cancellationToken = default)
        {
            Queries.Add(request);
            Page<Row> page = new([new Row(1, "Alex", "Blue")], new PageInfo(request.Page, request.PageSize, 1));
            return Task.FromResult(new HttpResult<Page<Row>>(Result<Page<Row>>.Success(page), new HttpResponseInfo()));
        }

        public Task<HttpResult<bool>> QueryAnyAsync(QueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<HttpResult<long>> QueryCountAsync(QueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
