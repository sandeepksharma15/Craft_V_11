using Microsoft.AspNetCore.Http;

namespace Craft.MultiTenant;

/// <summary>Select an untrusted tenant candidate; this never establishes or authorizes a tenant.</summary>
public interface ITenantIdentifierSource
{
    string? GetIdentifier(HttpContext context);
}
