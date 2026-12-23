using System.Net;
using System.Text.Json;
using Craft.Auditing.Model;
using Craft.Catalog.Client;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Core.Pagination;
using Craft.HttpServices.Models;
using Craft.MultiTenant;
using Craft.QuerySpec;
using Craft.Repositories;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class CatalogTests
{
    [Fact]
    public async Task QueryRequest_GridSearchRoundTrip_PagesAndCountsVisibleProducts()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        IProductsService products = catalog.Products;
        Assert.Equal(50, catalog.Services.GetRequiredService<IOptions<RepositoryOptions>>().Value.MaximumPageSize);

        _ = (await products.CreateAsync(new("Studio Keyboard", "Music", 12000), token)).Outcome.Value;
        _ = (await products.CreateAsync(new("Studio Controller", "Audio", 8000), token)).Outcome.Value;
        _ = (await products.CreateAsync(new("Camera_Bag", "Photography", 5000), token)).Outcome.Value;
        HttpResult<ProductDto> deleted = await products.CreateAsync(new("Studio Keyboard Spare", "Music", 6000), token);
        Assert.True((await products.DeleteAsync(deleted.Outcome.Value.Id, deleted.Response.ETag, token)).Outcome.IsSuccess);

        QueryRequest request = new QueryBuilder<ProductDto>()
            .Group(FilterLogic.Or, group => group.Where(product => product.Category, "Music")
                .Where(product => product.Category, "Audio"))
            .Where(product => product.PriceInCents, 5000, FilterOperator.GreaterThanOrEqual)
            .Search(product => product.Name, "%Keyboard%")
            .Search(product => product.Name, "%Controller%")
            .Search(product => product.Name, "Studio%", searchGroup: 2)
            .OrderBy(product => product.PriceInCents)
            .OrderBy(product => product.Name)
            .SetPage(2, 1)
            .Build();

        string json = JsonSerializer.Serialize(request);
        QueryRequest deserialized = JsonSerializer.Deserialize<QueryRequest>(json)!;
        HttpResult<Page<ProductDto>> result = await products.SearchAsync(deserialized, token);

        Assert.Equal("Studio Keyboard", Assert.Single(result.Outcome.Value.Items).Name);
        Assert.Equal(2, result.Outcome.Value.Pagination.TotalCount);
        Assert.Equal(2, (await products.QueryCountAsync(deserialized, token)).Outcome.Value);
        Assert.True((await products.QueryAnyAsync(deserialized, token)).Outcome.Value);

        QueryRequest escaped = new QueryBuilder<ProductDto>()
            .Search(product => product.Name, "Camera!_Bag", escapeCharacter: "!")
            .Build();
        Assert.Equal("Camera_Bag", Assert.Single((await products.SearchAsync(escaped, token)).Outcome.Value.Items).Name);

        QueryRequest invalid = new QueryBuilder<ProductDto>().Where("IsDeleted", true).Build();
        HttpResult<Page<ProductDto>> rejected = await products.SearchAsync(invalid, token);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.Response.StatusCode);
        Assert.True(rejected.Outcome.IsFailure);
    }

    [Fact]
    public async Task Crud_ValidationConcurrencyAndRestore_PreserveAudits()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        IProductsService products = catalog.Products;

        HttpResult<ProductDto> invalid = await products.CreateAsync(new("", "Music", -1), token);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Response.StatusCode);
        Assert.NotEmpty(invalid.Response.Problem!.Errors!);

        HttpResult<ProductDto> created = await products.CreateAsync(new("Keyboard", "Music", 10000), token);
        int id = created.Outcome.Value.Id;
        Assert.Equal(HttpStatusCode.Created, created.Response.StatusCode);
        Assert.NotNull(created.Response.ETag);
        Assert.NotNull(created.Response.Location);

        HttpResult<ProductDto> updated = await products.UpdateAsync(id, new("Keyboard", "Music", 9000), created.Response.ETag, token);
        Assert.Equal(9000, updated.Outcome.Value.PriceInCents);
        HttpResult<ProductDto> stale = await products.UpdateAsync(id, new("Old", "Music", 1), created.Response.ETag, token);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.Response.StatusCode);

        HttpResult deleted = await products.DeleteAsync(id, updated.Response.ETag, token);
        Assert.True(deleted.Outcome.IsSuccess);
        Assert.Equal(HttpStatusCode.NotFound, (await products.GetAsync(id, cancellationToken: token)).Response.StatusCode);

        HttpResult<ProductDto> restored = await products.RestoreAsync(id, deleted.Response.ETag, token);
        Assert.Equal(9000, restored.Outcome.Value.PriceInCents);

        await using AsyncServiceScope scope = catalog.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new TenantInfo<long>(1, "main"));
        CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        List<AuditTrail> audits = await context.AuditTrails.ToListAsync(token);
        Assert.Equal(4, audits.Count);
        Assert.All(audits, audit => Assert.Equal("1", audit.UserId));
        Assert.All(audits, audit => Assert.Equal("1", audit.TenantId));
        Assert.Contains(audits, audit => audit.Operation == AuditOperation.Created);
        Assert.Contains(audits, audit => audit.Operation == AuditOperation.Updated);
        Assert.Contains(audits, audit => audit.Operation == AuditOperation.SoftDeleted);
        Assert.Contains(audits, audit => audit.Operation == AuditOperation.Restored);
        Assert.NotEmpty(await context.Database.GetAppliedMigrationsAsync(token));
    }

    [Fact]
    public async Task AuditInsertFailure_RollsBackBusinessWriteAndReturnsSafeProblem()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        await using AsyncServiceScope scope = catalog.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextInitializer<long>>().Establish(new TenantInfo<long>(1, "main"));
        CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER RejectAudit BEFORE INSERT ON AuditTrails BEGIN SELECT RAISE(ABORT, 'private details'); END;",
            token);

        HttpResult<ProductDto> result = await catalog.Products.CreateAsync(new("Keyboard", "Music", 10000), token);

        Assert.Equal(HttpStatusCode.InternalServerError, result.Response.StatusCode);
        Assert.Equal("An unexpected error occurred.", result.Response.Problem!.Title);
        Assert.Null(result.Response.Problem.Detail);
        Assert.Empty(await context.Products.AsNoTracking().ToListAsync(token));
        Assert.Empty(await context.AuditTrails.AsNoTracking().ToListAsync(token));
    }

    [Fact]
    public async Task UnauthenticatedClient_CannotAccessCatalog()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: token);

        HttpResult<ProductDto> result = await catalog.Products.CreateAsync(new("Keyboard", "Music", 10000), token);

        Assert.Equal(HttpStatusCode.Unauthorized, result.Response.StatusCode);
        Assert.True(result.Outcome.IsFailure);
    }
}
