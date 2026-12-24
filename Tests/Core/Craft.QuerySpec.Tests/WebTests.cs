using System.Linq.Expressions;
using System.Net;
using System.Text.Json;
using Craft.Controllers;
using Craft.Controllers.Tests;
using Craft.Core.Pagination;
using Craft.Domain.Base;
using Craft.Testing.Repositories;
using Microsoft.AspNetCore.Mvc;
using Craft.HttpServices.Abstractions;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.Repositories;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Craft.QuerySpec.Tests;

public sealed class QueryCrudController(IQueryReadRepository<Item, int> queries, IRepository<Item, int> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : QueryEntityController<Item, Output, Input, Input, int>(queries, repository, options, mapper)
{
    #region Protected Properties

    protected override Expression<Func<Item, Output>> Projection => item => new Output(item.Id, item.Name, null);
    protected override QueryPolicy<Item> QueryPolicy => WebTests.Policy();

    #endregion Protected Properties

    #region Protected Methods

    protected override void ApplyUpdate(Input model, Item entity) => entity.Name = model.Name;

    #endregion Protected Methods
}

public sealed class QueryReadController(IQueryReadRepository<Item, int> queries, IOptions<RepositoryOptions> options, IMapper mapper)
    : QueryReadController<Item, Output, int>(queries, options, mapper)
{
    #region Protected Properties

    protected override Expression<Func<Item, Output>> Projection => item => new Output(item.Id, item.Name, null);
    protected override QueryPolicy<Item> QueryPolicy => WebTests.Policy();

    #endregion Protected Properties
}

public sealed class WebTests
{
    #region Public Methods

    public static QueryPolicy<Item> Policy() => new QueryPolicy<Item>().Allow("name", item => item.Name, true, FilterOperator.Contains, FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.Like, FilterOperator.NotLike);

    [Fact]
    public async Task AllControllerAndClientVariants_UseTheSameBoundedQueryContract()
    {
        await using Api api = await Api.Start(configure: services =>
        {
            services.AddScoped<QueryRepository<Item, int, Store>>();
            services.AddScoped<IQueryReadRepository<Item, int>>(provider => provider.GetRequiredService<QueryRepository<Item, int, Store>>());
            services.AddScoped<IQueryRepository<Item, int>>(provider => provider.GetRequiredService<QueryRepository<Item, int, Store>>());
        });
        _ = await api.Create("alpha");
        _ = await api.Create("beta");
        IMapper mapper = new Mapper(new TypeAdapterConfig());
        IHttpQueryService<Output>[] clients =
        [
            new HttpQueryReadService<Output, int>(api.Client, "api/queryread", mapper),
            new HttpQueryService<Output, Input, Input, int>(api.Client, "api/querycrud", mapper),
            new HttpQuerySoftDeleteService<Output, Input, Input, int>(api.Client, "api/querysoft", mapper),
            new HttpQueryReadService<Output>(api.Client, "api/queryread", mapper),
            new HttpQueryService<Output, Input, Input>(api.Client, "api/querycrud", mapper),
            new HttpQuerySoftDeleteService<Output, Input, Input>(api.Client, "api/querysoft", mapper)
        ];
        CancellationToken token = TestContext.Current.CancellationToken;
        foreach (IHttpQueryService<Output> client in clients)
        {
            QueryRequest request = new()
            {
                Filter = new FilterGroup { Filters = [new("name", FilterOperator.Equal, JsonSerializer.SerializeToElement("alpha"))] },
                Sort = [new("name", true)],
                PageSize = 1
            };
            HttpResult<Page<Output>> page = await client.SearchAsync(request, token);
            Assert.Equal("alpha", Assert.Single(page.Outcome.Value.Items).Name);
            Assert.Equal(1, (await client.QueryCountAsync(request, token)).Outcome.Value);
            Assert.True((await client.QueryAnyAsync(request, token)).Outcome.Value);
            QueryRequest built = new QueryBuilder<Output>()
                .Search("name", "!a_ph%", escapeCharacter: "!")
                .Search("name", "missing%")
                .Search("name", "%a", 2)
                .Where("name", "beta", FilterOperator.NotEqual)
                .OrderBy("name")
                .SetPage(1, 1)
                .Build();
            Assert.Equal("alpha", Assert.Single((await client.SearchAsync(built, token)).Outcome.Value.Items).Name);
            Assert.Equal(1, (await client.QueryCountAsync(built, token)).Outcome.Value);
            Assert.True((await client.QueryAnyAsync(built, token)).Outcome.Value);
            QueryRequest invalidPattern = new()
            {
                Filter = new FilterGroup
                {
                    Filters = [new QueryFilter("name", FilterOperator.Like, JsonSerializer.SerializeToElement("a!")) { EscapeCharacter = "!" }]
                }
            };
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SearchAsync(invalidPattern, token)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.QueryCountAsync(invalidPattern, token)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.QueryAnyAsync(invalidPattern, token)).Response.StatusCode);
            QueryRequest invalid = new() { Sort = [new("TenantId")] };
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SearchAsync(invalid, token)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.QueryCountAsync(invalid, token)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.QueryAnyAsync(invalid, token)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SearchAsync(new QueryRequest { PageSize = 51 }, token)).Response.StatusCode);
            _ = await Assert.ThrowsAsync<ArgumentNullException>(() => client.SearchAsync(null!, token));
            _ = await Assert.ThrowsAsync<ArgumentNullException>(() => client.QueryCountAsync(null!, token));
            _ = await Assert.ThrowsAsync<ArgumentNullException>(() => client.QueryAnyAsync(null!, token));
        }

        using HttpResponseMessage bypass = await api.Send(HttpMethod.Post, "queryread/query", new { IgnoreQueryFilters = true });
        Assert.Equal(HttpStatusCode.BadRequest, bypass.StatusCode);
        using HttpResponseMessage delete = await api.Send(HttpMethod.Post, "querycrud/deletebyquery", new QueryRequest());
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        _ = api.Client.DefaultRequestHeaders.Remove("Test-User");
        Assert.Equal(HttpStatusCode.Unauthorized, (await clients[0].SearchAsync(new QueryRequest(), token)).Response.StatusCode);
    }

    [Fact]
    public void DefaultKeyQueryControllers_AcceptCombinedRepositoryAndReadOnlyContract()
    {
        DefaultRepository repository = new();
        IOptions<RepositoryOptions> options = Options.Create(new RepositoryOptions());
        IMapper mapper = new Mapper(new TypeAdapterConfig());

        Assert.NotNull(new DefaultRead(repository, options, mapper));
        Assert.NotNull(new DefaultCrud(repository, options, mapper));
        Assert.NotNull(new DefaultSoft(repository, options, mapper));
    }

    #endregion Public Methods

    private sealed class DefaultRow : BaseEntity;

    private sealed class DefaultRepository : QueryRepositoryStub<DefaultRow>;

    [NonController]
    private sealed class DefaultRead(IQueryReadRepository<DefaultRow> repository, IOptions<RepositoryOptions> options, IMapper mapper)
        : Craft.Controllers.QueryReadController<DefaultRow, string>(repository, options, mapper)
    {
        protected override QueryPolicy<DefaultRow> QueryPolicy => new QueryPolicy<DefaultRow>();
        protected override Expression<Func<DefaultRow, string>> Projection => row => string.Empty;
    }

    [NonController]
    private sealed class DefaultCrud(IQueryRepository<DefaultRow> repository, IOptions<RepositoryOptions> options, IMapper mapper)
        : QueryEntityController<DefaultRow, string, Input, Input>(repository, options, mapper)
    {
        protected override QueryPolicy<DefaultRow> QueryPolicy => new QueryPolicy<DefaultRow>();
        protected override Expression<Func<DefaultRow, string>> Projection => row => string.Empty;
        protected override void ApplyUpdate(Input model, DefaultRow entity) { }
    }

    [NonController]
    private sealed class DefaultSoft(IQueryRepository<DefaultRow> repository, IOptions<RepositoryOptions> options, IMapper mapper)
        : QuerySoftDeleteEntityController<DefaultRow, string, Input, Input>(repository, options, mapper)
    {
        protected override QueryPolicy<DefaultRow> QueryPolicy => new QueryPolicy<DefaultRow>();
        protected override Expression<Func<DefaultRow, string>> Projection => row => string.Empty;
        protected override void ApplyUpdate(Input model, DefaultRow entity) { }
    }
}

public sealed class QuerySoftController(IQueryRepository<Item, int> repository,
    IOptions<RepositoryOptions> options, IMapper mapper)
    : QuerySoftDeleteEntityController<Item, Output, Input, Input, int>(repository, options, mapper)
{
    #region Protected Properties

    protected override Expression<Func<Item, Output>> Projection => item => new Output(item.Id, item.Name, null);
    protected override QueryPolicy<Item> QueryPolicy => WebTests.Policy();

    #endregion Protected Properties

    #region Protected Methods

    protected override void ApplyUpdate(Input model, Item entity) => entity.Name = model.Name;

    #endregion Protected Methods
}
