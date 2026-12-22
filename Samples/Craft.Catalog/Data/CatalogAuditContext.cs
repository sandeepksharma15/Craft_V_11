using Craft.Auditing.Abstractions;
using Craft.Auditing.Model;
using Microsoft.AspNetCore.Http;

namespace Craft.Catalog.Data;

public sealed class CatalogAuditContext(IHttpContextAccessor accessor) : IAuditContext
{
    public AuditIdentity GetIdentity()
        => new(accessor.HttpContext?.User.Identity?.Name, CorrelationId: accessor.HttpContext?.TraceIdentifier);
}
