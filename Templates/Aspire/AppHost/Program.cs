using System.Security.Cryptography;

var builder = DistributedApplication.CreateBuilder(args);
using RSA issuer = RSA.Create(3072);
var signingKey = builder.AddParameter("catalog-signing-key",
    Convert.ToBase64String(issuer.ExportPkcs8PrivateKey()), publishValueAsDefault: false, secret: true);

var api = builder.AddDotnetProject("api", "../Api/Api.csproj")
    .WithEnvironment("Catalog__PublicKey", Convert.ToBase64String(issuer.ExportSubjectPublicKeyInfo()))
    .WithHttpHealthCheck("/health/live");

var ui = builder.AddDotnetProject("ui", "../UI/UI.csproj")
    .WithEnvironment("Catalog__SigningKey", signingKey)
    .WithExternalHttpEndpoints()
    .WithReference(api)
    .WaitFor(api);

if (builder.Configuration["Tenant"] is string tenant)
{
    api.WithEnvironment("Tenant", tenant);
    ui.WithEnvironment("Tenant", tenant);
}

builder.Build().Run();
