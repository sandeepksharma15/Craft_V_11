using Craft.Permissions;

namespace Craft.Catalog.Security;

[PermissionResource("catalog.products", "Read", "Create", "Update", "Delete", "Approve", Group = "Products")]
public static partial class CatalogProductPermissions;
