using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Craft.Quickstart.Hosting;

// Only registered in the in-process TestServer; never use as a network authentication scheme.
internal sealed class SampleAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal const string RoleHeader = "Quickstart-Role";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string role = Request.Headers[RoleHeader].ToString();

        if (role is not ("Librarian" or "Reader"))
            return Task.FromResult(AuthenticateResult.NoResult());

        ClaimsIdentity identity = new([new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim(ClaimTypes.Role, role)], Scheme.Name);
        AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
