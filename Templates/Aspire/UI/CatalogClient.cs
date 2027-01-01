using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using CraftDesk.Administration;
using Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CraftDesk;

internal sealed class CatalogClient(IHttpClientFactory clients, IAuthorizationService authorization,
    AccessPolicy access, SigningCredentials credentials)
{
    public static void Register(WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<CatalogClient>();
        builder.Services.AddSingleton(provider =>
        {
            string key = builder.Configuration["Catalog:SigningKey"]
                ?? throw new InvalidOperationException("Configure the catalog signing key.");
            using RSA issuer = RSA.Create();
            issuer.ImportPkcs8PrivateKey(Convert.FromBase64String(key), out _);
            if (issuer.KeySize < 2048)
                throw new InvalidOperationException("Use an RSA key of at least 2048 bits.");

            return new SigningCredentials(new RsaSecurityKey(issuer.ExportParameters(true)), SecurityAlgorithms.RsaSha256);
        });
        builder.Services.AddHttpClient("catalog", client =>
        {
            client.BaseAddress = new Uri(builder.Environment.IsDevelopment() ? "http://api" : "https://api");
            client.Timeout = TimeSpan.FromSeconds(8);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
    }

    public async Task<ServiceOffering[]> ListAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/services");
        using HttpResponseMessage response = await SendAsync(user, CatalogContract.Permission, request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ServiceOffering[]>(cancellationToken) ?? [];
    }

    internal async Task<HttpResponseMessage> SendAsync(ClaimsPrincipal user, string permission,
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        AuthorizationResult result = await authorization.AuthorizeAsync(user, permission);
        if (!result.Succeeded)
            throw new UnauthorizedAccessException();

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = CatalogContract.Issuer,
            Audience = CatalogContract.Audience,
            TokenType = CatalogContract.TokenType,
            Expires = DateTime.UtcNow.AddMinutes(1),
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = user.FindFirstValue(ClaimTypes.NameIdentifier)!,
                ["permission"] = permission,
                ["scope"] = access.Scope
            }
        };

        string token = new JsonWebTokenHandler().CreateToken(descriptor);
        using HttpClient client = clients.CreateClient("catalog");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, cancellationToken);
    }
}
