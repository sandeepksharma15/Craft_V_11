using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Craft.Catalog.Data;
using Craft.Catalog.Models;
using Craft.Identity.Models;
using Craft.IdentityEF.Security;
using Craft.HttpServices.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class SecurityTests
{
    [Fact]
    public async Task BearerSession_UsesDurableMembershipAndRejectsReplay()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: token);
        IIdentitySessions<long> sessions = catalog.Services.GetRequiredService<IIdentitySessions<long>>();
        IDbContextFactory<CatalogSecurityContext> factory = catalog.Services.GetRequiredService<IDbContextFactory<CatalogSecurityContext>>();

        await using CatalogSecurityContext security = await factory.CreateDbContextAsync(token);
        // Only the isolated test account receives a password.
        await using (AsyncServiceScope scope = catalog.Services.CreateAsyncScope())
        {
            UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
            CraftUser<long> account = (await users.FindByIdAsync("1"))!;
            Assert.True((await users.AddPasswordAsync(account, "Catalog-Test-123!")).Succeeded);
        }
        using HttpResponseMessage signedIn = await catalog.Client.PostAsJsonAsync("/security/sign-in",
            new SecuritySignInRequest("catalog-demo", "Catalog-Test-123!", TenantIdentifier: "main"), token);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        IssuedIdentitySession first = (await signedIn.Content.ReadFromJsonAsync<IssuedIdentitySession>(token))!;
        Assert.NotNull(first);
        catalog.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", first.AccessToken);

        HttpResult<ProductDto> product = await catalog.Products.CreateAsync(new("Single tenant", "Books", 500), token);
        Assert.True(product.Outcome.IsSuccess);

        IssuedIdentitySession refreshed = (await sessions.RotateAsync(first.RefreshToken, "main", token))!;
        catalog.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        Assert.True((await catalog.Products.GetAsync(product.Outcome.Value.Id, cancellationToken: token)).Outcome.IsSuccess);

        Assert.Null(await sessions.RotateAsync(first.RefreshToken, "main", token));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await catalog.Products.GetAsync(product.Outcome.Value.Id, cancellationToken: token)).Response.StatusCode);

        using HttpResponseMessage secondSignIn = await catalog.Client.PostAsJsonAsync("/security/sign-in",
            new SecuritySignInRequest("catalog-demo", "Catalog-Test-123!", TenantIdentifier: "main"), token);
        Assert.Equal(HttpStatusCode.OK, secondSignIn.StatusCode);
        IssuedIdentitySession next = (await secondSignIn.Content.ReadFromJsonAsync<IssuedIdentitySession>(token))!;
        catalog.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", next.AccessToken);
        TenantMembership<long, long> membership = await security.Memberships.SingleAsync(row => row.UserId == 1 && row.TenantId == 1, token);
        membership.IsActive = false;
        await security.SaveChangesAsync(token);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await catalog.Products.GetAsync(product.Outcome.Value.Id, cancellationToken: token)).Response.StatusCode);
    }
}
