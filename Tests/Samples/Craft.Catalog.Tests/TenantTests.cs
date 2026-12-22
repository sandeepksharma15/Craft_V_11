using System.Net;
using Craft.Auditing.Model;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Core.Pagination;
using Craft.HttpServices.Models;
using Craft.QuerySpec;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class TenantTests
{
    [Fact]
    public async Task Catalog_EnforcesMembershipQueryIsolationWritesAndAuditAttribution()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);

        HttpResult<ProductDto> first = await catalog.Products.CreateAsync(new("Main private", "Music", 100), token);
        int firstId = first.Outcome.Value.Id;
        Assert.True((await catalog.Products.DeleteAsync(firstId, first.Response.ETag, token)).Outcome.IsSuccess);

        SetHeader(catalog.Client, "Catalog-Tenant", "other");
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.GetAsync(firstId, cancellationToken: token)).Response.StatusCode);

        SetHeader(catalog.Client, "Catalog-Demo", "2");
        HttpResult<ProductDto> second = await catalog.Products.CreateAsync(new("Other private", "Music", 200), token);
        Assert.True(second.Outcome.IsSuccess);
        Assert.Equal(HttpStatusCode.NotFound, (await catalog.Products.GetAsync(firstId, cancellationToken: token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await catalog.Products.RestoreAsync(firstId, first.Response.ETag, token)).Response.StatusCode);
        QueryRequest request = new QueryBuilder<ProductDto>().Search(row => row.Name, "%private").Build();
        HttpResult<Page<ProductDto>> other = await catalog.Products.SearchAsync(request, token);
        Assert.Equal("Other private", Assert.Single(other.Outcome.Value.Items).Name);
        Assert.Equal(1, other.Outcome.Value.Pagination.TotalCount);
        Assert.Equal(1, (await catalog.Products.QueryCountAsync(request, token)).Outcome.Value);

        SetHeader(catalog.Client, "Catalog-Demo", "1");
        SetHeader(catalog.Client, "Catalog-Tenant", "main");
        Assert.Equal(HttpStatusCode.NotFound,
            (await catalog.Products.UpdateAsync(second.Outcome.Value.Id, new("Attempt", "Music", 1), second.Response.ETag, token)).Response.StatusCode);
        Assert.Empty((await catalog.Products.SearchAsync(request, token)).Outcome.Value.Items);

        await using AsyncServiceScope scope = catalog.Services.CreateAsyncScope();
        CatalogDbContext context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        List<AuditTrail> audits = await context.AuditTrails.AsNoTracking().ToListAsync(token);
        Assert.Equal(3, audits.Count);
        Assert.Equal(2, audits.Count(audit => audit.TenantId == "1" && audit.UserId == "catalog-demo"));
        Assert.Single(audits, audit => audit.TenantId == "2" && audit.UserId == "catalog-demo-other");
    }

    private static void SetHeader(HttpClient client, string key, string value)
    {
        client.DefaultRequestHeaders.Remove(key);
        client.DefaultRequestHeaders.Add(key, value);
    }
}
