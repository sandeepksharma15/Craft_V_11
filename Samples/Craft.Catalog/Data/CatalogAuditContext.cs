using System.Globalization;
using Craft.Auditing.Abstractions;
using Craft.Auditing.Model;
using Craft.Core.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Craft.Catalog.Data;

public sealed class CatalogAuditContext(IHttpContextAccessor accessor, ICurrentTenant<long> tenant) : IAuditContext
{
    public AuditIdentity GetIdentity()
    {
        string? tenantId = tenant.TryGetId(out long id) ? id.ToString(CultureInfo.InvariantCulture) : null;

        return new AuditIdentity(accessor.HttpContext?.User.FindFirst("sub")?.Value, tenantId, accessor.HttpContext?.TraceIdentifier);
    }
}
