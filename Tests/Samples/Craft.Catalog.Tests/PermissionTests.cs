using System.Net;
using System.Net.Http.Json;
using Craft.Catalog.Models;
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
}
