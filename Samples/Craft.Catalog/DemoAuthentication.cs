using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Craft.Catalog;

// Only used inside the sample's in-process TestServer; never register this in a listening host.
internal sealed class DemoAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Catalog-Demo", out var demo) || demo.Count != 1 || demo[0] is not ("1" or "2"))
            return Task.FromResult(AuthenticateResult.NoResult());

        string name = demo[0] == "1" ? "catalog-demo" : "catalog-demo-other";
        List<Claim> claims = [new(ClaimTypes.Name, name), new("sub", demo[0]!)];

        if (Request.Headers.TryGetValue("Catalog-Tenant", out var tenant) && tenant.Count == 1)
            claims.Add(new Claim("catalog_tenant", tenant[0]!));

        ClaimsIdentity identity = new(claims, Scheme.Name);
        AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
