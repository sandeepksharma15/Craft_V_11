using System.Net;
using System.Net.Http.Json;
using Craft.Catalog.Models;
using Craft.HttpServices.Models;
using Craft.QuerySpec;
using Craft.Catalog.Security;
using Craft.Permissions;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class PermissionTests
{
    [Fact]
    public async Task PermissionsProtectRealRoutesAndExposeOnlyCurrentScopeSnapshot()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        HttpClient client = catalog.Client;
        const string prefix = "/api/v1/catalog/permissions";
        PermissionSnapshot snapshot = (await client.GetFromJsonAsync<PermissionSnapshot>(prefix + "/snapshot", token))!;
        Assert.True(CatalogAuthorization.Catalog.HasPermission(snapshot, CatalogProductPermissions.Approve, PermissionScope.Tenant));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/catalog/access/approve", null, token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/v1/catalog/access/page", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(prefix + "/roles", token)).StatusCode);
        Assert.True((await client.GetAsync(prefix + "/snapshot", token)).Headers.CacheControl?.NoStore);

        client.DefaultRequestHeaders.Remove("Catalog-Demo");
        client.DefaultRequestHeaders.Add("Catalog-Demo", "2");
        client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        client.DefaultRequestHeaders.Add("Catalog-Tenant", "other");
        snapshot = (await client.GetFromJsonAsync<PermissionSnapshot>(prefix + "/snapshot", token))!;
        Assert.False(CatalogAuthorization.Catalog.HasPermission(snapshot, CatalogProductPermissions.Approve, PermissionScope.Tenant));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/catalog/access/approve", null, token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(prefix + "/roles", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(prefix + "/roles",
            new RoleInput("bad", "Bad", [PermissionCatalog.ManageRoles]), token)).StatusCode);

        IPermissionProvisioner<long, long> provisioner = catalog.Services.GetRequiredService<IPermissionProvisioner<long, long>>();
        Assert.True((await provisioner.RevokeTenantRoleAsync(2, 2, "catalog.operator", token)).IsSuccess);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/catalog/access/page", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await catalog.Products.CreateAsync(new("Not authorized", "Test", 100), token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.CountAsync(token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/Products", token)).StatusCode);
        snapshot = (await client.GetFromJsonAsync<PermissionSnapshot>(prefix + "/snapshot", token))!;
        Assert.False(CatalogAuthorization.Catalog.HasPermission(snapshot, CatalogProductPermissions.Read, PermissionScope.Tenant));

        client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(prefix + "/snapshot", token)).StatusCode);
    }

    [Fact]
    public async Task CrudConvention_ViewerCanReadButCannotMutateThroughAnyInheritedRoute()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(cancellationToken: token);
        HttpClient client = catalog.Client;
        client.DefaultRequestHeaders.Remove("Catalog-Demo");
        client.DefaultRequestHeaders.Add("Catalog-Demo", "2");
        client.DefaultRequestHeaders.Remove("Catalog-Tenant");
        client.DefaultRequestHeaders.Add("Catalog-Tenant", "other");

        ProductInput input = new("Protected product", "Test", 100);
        HttpResult<ProductDto> created = await catalog.Products.CreateAsync(input, token);
        HttpResult<ProductDto> retired = await catalog.Products.CreateAsync(new("Retired product", "Test", 200), token);
        Assert.True(created.Outcome.IsSuccess);
        Assert.True(retired.Outcome.IsSuccess);

        int id = created.Outcome.Value.Id;
        int retiredId = retired.Outcome.Value.Id;
        HttpResult deleted = await catalog.Products.DeleteAsync(retiredId, retired.Response.ETag, token);
        Assert.True(deleted.Outcome.IsSuccess);

        IPermissionProvisioner<long, long> provisioner = catalog.Services.GetRequiredService<IPermissionProvisioner<long, long>>();
        Assert.True((await provisioner.AssignTenantRoleAsync(2, 2, "catalog.viewer", token)).IsSuccess);
        Assert.True((await provisioner.RevokeTenantRoleAsync(2, 2, "catalog.operator", token)).IsSuccess);

        QueryRequest request = new QueryBuilder<ProductDto>().Build();
        Assert.True((await catalog.Products.GetAsync(id, cancellationToken: token)).Outcome.IsSuccess);
        Assert.True((await catalog.Products.GetDeletedAsync(retiredId, token)).Outcome.IsSuccess);
        Assert.True((await catalog.Products.ExistsAsync(id, token)).Outcome.Value);
        Assert.True((await catalog.Products.AnyAsync(token)).Outcome.Value);
        Assert.Equal(1, (await catalog.Products.CountAsync(token)).Outcome.Value);
        Assert.Single((await catalog.Products.GetPageAsync(cancellationToken: token)).Outcome.Value.Items);
        Assert.Single((await catalog.Products.SearchAsync(request, token)).Outcome.Value.Items);
        Assert.True((await catalog.Products.QueryAnyAsync(request, token)).Outcome.Value);
        Assert.Equal(1, (await catalog.Products.QueryCountAsync(request, token)).Outcome.Value);

        ProductInput changed = new("Attempted change", "Test", 999);
        EntityReference<int> reference = new(id, created.Response.ETag);
        EntityReference<int> retiredReference = new(retiredId, deleted.Response.ETag);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.CreateAsync(changed, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.CreateBatchAsync([changed], token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.UpdateAsync(id, changed, created.Response.ETag, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.UpdateBatchAsync([new(id, changed, created.Response.ETag)], token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.DeleteAsync(id, created.Response.ETag, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.DeleteBatchAsync([reference], token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.RestoreAsync(retiredId, deleted.Response.ETag, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.RestoreBatchAsync([retiredReference], token)).Response.StatusCode);

        Assert.Equal(input.Name, (await catalog.Products.GetAsync(id, cancellationToken: token)).Outcome.Value.Name);
        Assert.Equal(1, (await catalog.Products.CountAsync(token)).Outcome.Value);

        Assert.True((await provisioner.RevokeTenantRoleAsync(2, 2, "catalog.viewer", token)).IsSuccess);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.GetAsync(id, cancellationToken: token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.GetDeletedAsync(retiredId, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.ExistsAsync(id, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.AnyAsync(token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.CountAsync(token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.GetPageAsync(cancellationToken: token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.SearchAsync(request, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.QueryAnyAsync(request, token)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await catalog.Products.QueryCountAsync(request, token)).Response.StatusCode);
    }
}
