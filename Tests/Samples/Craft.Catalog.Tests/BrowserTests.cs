using System.Net;
using System.Text.RegularExpressions;
using Craft.Catalog.Security;
using Craft.Identity.Models;
using Craft.Permissions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Craft.Catalog.Tests;

public sealed class BrowserTests
{
    private const string Password = "Catalog-Browser-Test-123!";

    [Fact]
    public async Task BrowserSession_EnforcesPermissionsTenantAndAntiforgery()
    {
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: TestContext.Current.CancellationToken);
        await ConfigureAccountAsync(catalog, "1", reader: true);
        BrowserClient browser = new(catalog.Client);

        // Demo/bearer defaults must not authenticate browser routes.
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Demo", "1");
        catalog.Client.DefaultRequestHeaders.Add("Catalog-Tenant", "main");
        using HttpResponseMessage anonymous = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        catalog.Client.DefaultRequestHeaders.Clear();

        using HttpResponseMessage signInPage = await browser.GetAsync("/browser/sign-in");
        Assert.Equal(HttpStatusCode.OK, signInPage.StatusCode);
        Assert.True(signInPage.Headers.CacheControl!.NoStore);
        string anonymousToken = await ReadTokenAsync(signInPage);

        using HttpResponseMessage missing = await browser.PostAsync("/browser/session/sign-in",
            ("userName", "catalog-demo"), ("password", Password));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        using HttpResponseMessage wrong = await browser.PostAsync("/browser/session/sign-in",
            ("userName", "catalog-demo"), ("password", "incorrect"), Token(anonymousToken));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using HttpResponseMessage signedIn = await browser.PostAsync("/browser/session/sign-in",
            ("userName", "catalog-demo"), ("password", Password), Token(anonymousToken),
            ("returnUrl", "https://untrusted.example/"));
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        Assert.Equal("/browser/catalog/main", signedIn.Headers.Location!.OriginalString);
        string cookie = Assert.Single(signedIn.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("__Host-CatalogBrowser=", StringComparison.Ordinal));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);

        using HttpResponseMessage page = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.CacheControl!.NoStore);
        string html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Approve product", html);
        Assert.Contains("Product creation available", html);
        Assert.Contains("Reader page", html);
        Assert.Contains("catalog-demo", html);
        string authenticatedToken = ReadToken(html);

        using HttpResponseMessage nativeRole = await browser.GetAsync("/browser/reader");
        Assert.Equal(HttpStatusCode.OK, nativeRole.StatusCode);
        using HttpResponseMessage otherTenant = await browser.GetAsync("/browser/catalog/other");
        Assert.Equal(HttpStatusCode.Forbidden, otherTenant.StatusCode);
        using HttpResponseMessage bearerApi = await browser.GetAsync("/api/Products");
        Assert.Equal(HttpStatusCode.Unauthorized, bearerApi.StatusCode);

        using HttpResponseMessage csrf = await browser.PostAsync("/browser/approve/main");
        Assert.Equal(HttpStatusCode.BadRequest, csrf.StatusCode);
        using HttpResponseMessage wrongIdentityToken = await browser.PostAsync("/browser/approve/main", Token(anonymousToken));
        Assert.Equal(HttpStatusCode.BadRequest, wrongIdentityToken.StatusCode);
        using HttpResponseMessage approve = await browser.PostAsync("/browser/approve/main", Token(authenticatedToken));
        Assert.Equal(HttpStatusCode.NoContent, approve.StatusCode);

        IPermissionProvisioner<long, long> provisioner = catalog.Services.GetRequiredService<IPermissionProvisioner<long, long>>();
        Assert.True((await provisioner.AssignTenantRoleAsync(1, 1, "catalog.viewer", TestContext.Current.CancellationToken)).IsSuccess);
        Assert.True((await provisioner.RevokeTenantRoleAsync(1, 1, "catalog.admin", TestContext.Current.CancellationToken)).IsSuccess);
        Assert.True((await provisioner.RevokeTenantRoleAsync(1, 1, "catalog.operator", TestContext.Current.CancellationToken)).IsSuccess);

        using HttpResponseMessage viewer = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.OK, viewer.StatusCode);
        string viewerHtml = await viewer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Approve product", viewerHtml);
        Assert.DoesNotContain("Product creation available", viewerHtml);
        using HttpResponseMessage forbidden = await browser.PostAsync("/browser/approve/main", Token(authenticatedToken));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using HttpResponseMessage crossTenant = await browser.PostAsync("/browser/approve/other", Token(authenticatedToken));
        Assert.Equal(HttpStatusCode.Forbidden, crossTenant.StatusCode);

        using HttpResponseMessage getLogout = await browser.GetAsync("/browser/session/sign-out");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, getLogout.StatusCode);
        using HttpResponseMessage invalidLogout = await browser.PostAsync("/browser/session/sign-out");
        Assert.Equal(HttpStatusCode.BadRequest, invalidLogout.StatusCode);
        using HttpResponseMessage stillSignedIn = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);
        Assert.True((await provisioner.RevokeTenantRoleAsync(1, 1, "catalog.viewer", TestContext.Current.CancellationToken)).IsSuccess);
        using HttpResponseMessage noRead = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.Forbidden, noRead.StatusCode);
        using HttpResponseMessage logout = await browser.PostAsync("/browser/session/sign-out", Token(ReadToken(viewerHtml)));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        using HttpResponseMessage afterLogout = await browser.GetAsync("/browser/catalog/main");
        Assert.Equal(HttpStatusCode.Redirect, afterLogout.StatusCode);
    }

    [Fact]
    public async Task BrowserSession_StampChangeRevokesCookieAndNativeRoleIsIndependent()
    {
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: TestContext.Current.CancellationToken);
        await ConfigureAccountAsync(catalog, "2");
        BrowserClient browser = new(catalog.Client);

        using HttpResponseMessage login = await browser.GetAsync("/browser/sign-in");
        using HttpResponseMessage signedIn = await browser.PostAsync("/browser/session/sign-in",
            ("userName", "catalog-demo-other"), ("password", Password), ("tenant", "other"), Token(await ReadTokenAsync(login)));
        Assert.Equal(HttpStatusCode.Redirect, signedIn.StatusCode);
        Assert.Equal("/browser/catalog/other", signedIn.Headers.Location!.OriginalString);
        using HttpResponseMessage tenant = await browser.GetAsync("/browser/catalog/other");
        Assert.Equal(HttpStatusCode.OK, tenant.StatusCode);
        Assert.DoesNotContain("Reader page", await tenant.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using HttpResponseMessage role = await browser.GetAsync("/browser/reader");
        Assert.Equal(HttpStatusCode.Forbidden, role.StatusCode);

        await using (AsyncServiceScope scope = catalog.Services.CreateAsyncScope())
        {
            UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
            CraftUser<long> user = (await users.FindByIdAsync("2"))!;
            Assert.True((await users.UpdateSecurityStampAsync(user)).Succeeded);
        }

        using HttpResponseMessage revoked = await browser.GetAsync("/browser/catalog/other");
        Assert.Equal(HttpStatusCode.Redirect, revoked.StatusCode);
    }

    [Fact]
    public async Task BrowserSession_DoesNotIssueCookieForMfaOrInactiveAccount()
    {
        await using CatalogSession catalog = await CatalogSession.StartAsync(authenticated: false, cancellationToken: TestContext.Current.CancellationToken);
        await ConfigureAccountAsync(catalog, "1");
        await ConfigureAccountAsync(catalog, "2");
        await using (AsyncServiceScope scope = catalog.Services.CreateAsyncScope())
        {
            UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
            CraftUser<long> first = (await users.FindByIdAsync("1"))!;
            Assert.True((await users.SetTwoFactorEnabledAsync(first, true)).Succeeded);
            CraftUser<long> second = (await users.FindByIdAsync("2"))!;
            second.IsActive = false;
            Assert.True((await users.UpdateAsync(second)).Succeeded);
        }

        BrowserClient browser = new(catalog.Client);
        using HttpResponseMessage login = await browser.GetAsync("/browser/sign-in");
        string token = await ReadTokenAsync(login);
        foreach (string name in new[] { "catalog-demo", "catalog-demo-other" })
        {
            using HttpResponseMessage denied = await browser.PostAsync("/browser/session/sign-in",
                ("userName", name), ("password", Password), Token(token));
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
            Assert.False(denied.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies)
                && cookies.Any(value => value.StartsWith("__Host-CatalogBrowser=", StringComparison.Ordinal)));
        }
    }

    private static async Task ConfigureAccountAsync(CatalogSession catalog, string id, bool reader = false)
    {
        await using AsyncServiceScope scope = catalog.Services.CreateAsyncScope();
        UserManager<CraftUser<long>> users = scope.ServiceProvider.GetRequiredService<UserManager<CraftUser<long>>>();
        CraftUser<long> account = (await users.FindByIdAsync(id))!;
        Assert.True((await users.AddPasswordAsync(account, Password)).Succeeded);

        if (reader)
        {
            RoleManager<CraftRole<long>> roles = scope.ServiceProvider.GetRequiredService<RoleManager<CraftRole<long>>>();
            Assert.True((await roles.CreateAsync(new() { Name = "catalog-reader" })).Succeeded);
            Assert.True((await users.AddToRoleAsync(account, "catalog-reader")).Succeeded);
        }
    }

    private static (string, string) Token(string value) => ("__RequestVerificationToken", value);

    private static async Task<string> ReadTokenAsync(HttpResponseMessage response)
        => ReadToken(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    private static string ReadToken(string html)
    {
        Match token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(token.Success, "Expected server-generated antiforgery input.");
        return WebUtility.HtmlDecode(token.Groups[1].Value);
    }

    private sealed class BrowserClient(HttpClient client)
    {
        private static readonly Uri Origin = new("https://localhost/");
        private readonly CookieContainer _cookies = new();

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

        public Task<HttpResponseMessage> PostAsync(string path, params (string Name, string Value)[] values)
            => SendAsync(HttpMethod.Post, path, new FormUrlEncodedContent(values.Select(pair =>
                new KeyValuePair<string, string>(pair.Name, pair.Value))));

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
        {
            Uri address = new(Origin, path);
            using HttpRequestMessage request = new(method, address) { Content = content };
            string cookiesHeader = _cookies.GetCookieHeader(address);
            if (!string.IsNullOrEmpty(cookiesHeader))
                request.Headers.Add("Cookie", cookiesHeader);
            HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            if (response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies))
                foreach (string cookie in cookies)
                    _cookies.SetCookies(address, cookie);

            return response;
        }
    }
}
