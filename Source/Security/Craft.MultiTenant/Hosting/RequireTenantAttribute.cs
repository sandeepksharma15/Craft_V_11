using Microsoft.AspNetCore.Authorization;

namespace Craft.MultiTenant;

/// <summary>Requires an authenticated, authorized tenant on a controller or endpoint.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class RequireTenantAttribute : AuthorizeAttribute
{
    internal const string PolicyName = "Craft.EstablishedTenant";

    public RequireTenantAttribute() : base(PolicyName) { }
}
