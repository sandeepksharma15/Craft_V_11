using Craft.Permissions;

namespace Craft.Catalog.Interactive.Models;

public sealed record CatalogAccount(long Id, string Name);

public sealed record CatalogTenant(string Identifier);

public sealed record RolePage(IReadOnlyList<RoleDefinition> Roles, IReadOnlyList<Guid> Assigned, bool HasNext);

public sealed record AccountPage(IReadOnlyList<CatalogAccount> Accounts, bool HasNext);

public sealed record CatalogNotice(Guid Id, string Title, string Message, DateTime CreatedOnUtc, DateTime? ReadOnUtc);
