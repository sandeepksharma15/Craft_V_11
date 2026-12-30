using System.Security.Cryptography;
using Domain;
using Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddSingleton<IServiceCatalog, ServiceCatalog>();
builder.Services.AddProblemDetails();

string publicKey = builder.Configuration["Catalog:PublicKey"]
    ?? throw new InvalidOperationException("Configure the catalog public key.");
using RSA issuer = RSA.Create();
issuer.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
if (issuer.KeySize < 2048)
    throw new InvalidOperationException("Use an RSA key of at least 2048 bits.");

string scope = builder.Configuration["Tenant"] is string tenant ? $"tenant:{tenant}" : "application";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.MapInboundClaims = false;
    options.IncludeErrorDetails = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = CatalogContract.Issuer,
        ValidAudience = CatalogContract.Audience,
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ValidTypes = [CatalogContract.TokenType],
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new RsaSecurityKey(issuer),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromSeconds(5)
    };
});
builder.Services.AddAuthorization(options =>
    options.AddPolicy(CatalogContract.Permission, policy => policy.RequireAuthenticatedUser()
        .RequireClaim("sub")
        .RequireClaim("permission", CatalogContract.Permission)
        .RequireClaim("scope", scope)));

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health/live");
app.MapGet("/api/services", (IServiceCatalog catalog) => catalog.List())
    .RequireAuthorization(CatalogContract.Permission);
app.Run();
