using System.Security.Claims;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.Permissions;

namespace Craft.Catalog.Interactive.Security;

public sealed record BrowserAccessSnapshot(string Session, string Tenant, string UserId, string Name,
    IReadOnlyList<string> Roles, PermissionSnapshot Permissions, string AntiforgeryToken)
{
    public const string SessionClaim = "catalog.browser.session";

    public ClaimsPrincipal ToDisplayPrincipal()
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, UserId), new(ClaimTypes.Name, Name)];
        claims.AddRange(Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "BrowserDisplay"));
    }
}

public interface IBrowserAccessService
{
    Task<HttpResult<BrowserAccessSnapshot>> GetAccessAsync(CancellationToken cancellationToken);
    Task<HttpResult> ApproveAsync(CancellationToken cancellationToken);
    Task<HttpResult> SignOutAsync(CancellationToken cancellationToken);
}

public sealed class BrowserAccessService(HttpClient client) : HttpServiceBase(client), IBrowserAccessService
{
    public Task<HttpResult<BrowserAccessSnapshot>> GetAccessAsync(CancellationToken cancellationToken)
        => SendAsync<BrowserAccessSnapshot>(HttpMethod.Get, "access", cancellationToken: cancellationToken);

    public Task<HttpResult> ApproveAsync(CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Post, "approve", cancellationToken: cancellationToken);

    public Task<HttpResult> SignOutAsync(CancellationToken cancellationToken)
        => SendAsync(HttpMethod.Post, "sign-out", cancellationToken: cancellationToken);
}
