using Craft.Generated;
using Craft.Permissions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Craft.MultiTenant;

namespace Craft.Catalog.Security;

[PermissionResource("catalog.products", "Read", "Create", "Update", "Delete", "Approve", Group = "Products")]
public static partial class CatalogProductPermissions;

public static class CatalogAuthorization
{
    public static PermissionCatalog Catalog { get; } = new(GeneratedPermissionCatalog.Definitions,
    [
        new("catalog.admin", "Catalog administrator", PermissionScope.Tenant,
            [PermissionCatalog.ManageRoles, PermissionCatalog.AssignRoles, CatalogProductPermissions.Read,
             CatalogProductPermissions.Create, CatalogProductPermissions.Update, CatalogProductPermissions.Delete, CatalogProductPermissions.Approve]),
        new("catalog.operator", "Catalog operator", PermissionScope.Tenant,
            [CatalogProductPermissions.Read, CatalogProductPermissions.Create, CatalogProductPermissions.Update, CatalogProductPermissions.Delete], true),
        new("catalog.viewer", "Catalog viewer", PermissionScope.Tenant, [CatalogProductPermissions.Read], true),
        new("catalog.approver", "Catalog approver", PermissionScope.Tenant, [CatalogProductPermissions.Approve], true)
    ]);

    public static void MapCatalogPermissions(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapCraftPermissionEndpoints<long>("/api/v1/catalog/permissions").RequireTenant();
        RouteGroupBuilder group = endpoints.MapGroup("/api/v1/catalog/access").RequireTenant();
        group.MapGet("/page", () => Results.NoContent()).RequireCraftRole("catalog.operator");
        group.MapPost("/approve", () => Results.NoContent()).RequirePermission(CatalogProductPermissions.Approve);
    }
}
