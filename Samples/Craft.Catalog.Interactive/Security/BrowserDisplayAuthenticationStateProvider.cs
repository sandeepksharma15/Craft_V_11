using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Craft.Catalog.Interactive.Security;

/// <summary>Browser-only display identity; the HTTP server never consumes this principal.</summary>
public sealed class BrowserDisplayAuthenticationStateProvider : AuthenticationStateProvider
{
    private AuthenticationState _state = new(new ClaimsPrincipal(new ClaimsIdentity()));

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(_state);

    public void SetAccess(BrowserAccessSnapshot? access)
    {
        _state = new(access?.ToDisplayPrincipal() ?? new ClaimsPrincipal(new ClaimsIdentity()));
        NotifyAuthenticationStateChanged(Task.FromResult(_state));
    }
}
