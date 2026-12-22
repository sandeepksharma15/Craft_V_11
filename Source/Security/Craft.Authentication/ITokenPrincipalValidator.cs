using System.Security.Claims;

namespace Craft.Authentication;

/// <summary>Optional singleton validation policy, evaluated after signature and token revocation checks.</summary>
public interface ITokenPrincipalValidator
{
    Task<bool> ValidateAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}
