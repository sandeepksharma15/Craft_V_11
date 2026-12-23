using Craft.Catalog.Interactive.Models;
using Craft.HttpServices.Models;
using Craft.HttpServices.Services;
using Craft.Permissions;

namespace Craft.Catalog.Interactive.Security;

public sealed class BrowserCatalogService(HttpClient client) : HttpServiceBase(client)
{
    public Task<HttpResult<IReadOnlyList<CatalogTenant>>> TenantsAsync(CancellationToken token)
        => SendAsync<IReadOnlyList<CatalogTenant>>(HttpMethod.Get, "tenants", cancellationToken: token);

    public Task<HttpResult<AccountPage>> AccountsAsync(int page, CancellationToken token)
        => SendAsync<AccountPage>(HttpMethod.Get, $"administration/accounts?page={page}", cancellationToken: token);

    public Task<HttpResult<RolePage>> RolesAsync(int page, long? userId, CancellationToken token)
        => SendAsync<RolePage>(HttpMethod.Get, $"administration/roles?page={page}{(userId is { } id ? $"&userId={id}" : "")}", cancellationToken: token);

    public Task<HttpResult<Guid>> CreateRoleAsync(RoleInput input, CancellationToken token)
        => SendAsync<Guid>(HttpMethod.Post, "permissions/roles", input, cancellationToken: token);

    public Task<HttpResult<Guid>> CloneRoleAsync(RoleClone input, CancellationToken token)
        => SendAsync<Guid>(HttpMethod.Post, "permissions/roles/clone", input, cancellationToken: token);

    public Task<HttpResult> UpdateRoleAsync(Guid id, RoleUpdate input, CancellationToken token)
        => SendAsync(HttpMethod.Put, $"permissions/roles/{id}", input, cancellationToken: token);

    public Task<HttpResult> DeactivateRoleAsync(Guid id, CancellationToken token)
        => SendAsync(HttpMethod.Delete, $"permissions/roles/{id}", cancellationToken: token);

    public Task<HttpResult> SetRoleAsync(long userId, Guid roleId, bool assign, CancellationToken token)
        => SendAsync(assign ? HttpMethod.Put : HttpMethod.Delete, $"permissions/users/{userId}/roles/{roleId}", cancellationToken: token);

    public Task<HttpResult<IReadOnlyList<CatalogNotice>>> NoticesAsync(int page, CancellationToken token)
        => SendAsync<IReadOnlyList<CatalogNotice>>(HttpMethod.Get, $"notifications?includeRead=true&page={page}&pageSize=1", cancellationToken: token);

    public Task<HttpResult<long>> UnreadAsync(CancellationToken token)
        => SendAsync<long>(HttpMethod.Get, "notifications/unread", cancellationToken: token);

    public Task<HttpResult> MarkReadAsync(Guid id, CancellationToken token)
        => SendAsync(HttpMethod.Post, $"notifications/{id}/read", cancellationToken: token);

    public Task<HttpResult> DismissAsync(Guid id, CancellationToken token)
        => SendAsync(HttpMethod.Delete, $"notifications/{id}", cancellationToken: token);
}

internal sealed class BrowserAuthorizationObserver(HttpMessageHandler inner, Action<System.Net.HttpStatusCode> denied)
    : DelegatingHandler(inner)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
            && request.RequestUri is { } uri && !uri.AbsolutePath.EndsWith("/access", StringComparison.Ordinal))
            denied(response.StatusCode);

        return response;
    }
}
