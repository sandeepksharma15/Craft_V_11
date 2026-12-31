using CraftModules;
using Craft.Permissions;
using Microsoft.AspNetCore.Authorization;

namespace CraftDesk.Administration;

public sealed class AccessPolicy
{
    public const string Workspace = "workspace.use";
    public const string Configure = "workspace.configure";
    public const string ReadCatalog = "catalog.read";
    public const string ReadAudit = "audit.read";
    public const string ReadAccounts = "accounts.read";
    public const string Assign = PermissionCatalog.AssignRoles;

    public string Scope { get; }
    public string DefaultRole { get; }
    public PermissionCatalog Catalog { get; }

    public AccessPolicy(string? tenant)
    {
        if (tenant is not null && !PermissionCatalog.IsCode(tenant))
            throw new InvalidOperationException("Tenant must be a stable lowercase code.");

        Scope = tenant is null ? "application" : $"tenant:{tenant}";
        DefaultRole = tenant is null ? "member" : "unassigned";
        PermissionScope scope = tenant is null ? PermissionScope.Application : PermissionScope.Tenant;
        string[] read = ModuleHost.Items.Select(module => module.Read).ToArray();
        string[] write = ModuleHost.Items.Select(module => module.Write).ToArray();
        Catalog = new PermissionCatalog(
            [new(Workspace, "Use personal workspace"), new(Configure, "Configure workspace"),
             new(ReadCatalog, "Read catalog"), new(ReadAudit, "View access history"), new(ReadAccounts, "View accounts"),
             .. ModuleHost.Items.SelectMany(module => new PermissionDefinition[]
             {
                 new(module.Read, $"Read {module.Title}"), new(module.Write, $"Manage {module.Title}")
             })],
            [
                new("administrator", "Administrator", scope, [Workspace, Configure, ReadCatalog, ReadAudit, ReadAccounts, Assign, .. read, .. write]),
                new("auditor", "Auditor", scope, [Workspace, ReadCatalog, ReadAudit, .. read], Delegable: true),
                new("member", "Member", scope, [Workspace, ReadCatalog, .. read, .. write], Delegable: true),
                new("suspended", "Suspended", scope, [], Delegable: true)
            ]);
    }

    public bool Allows(string? role, string permission)
        => Catalog.Roles.Any(item => item.Code == role && item.Permissions.Contains(permission));

    public bool Delegable(string role)
        => Catalog.Roles.Any(item => item.Code == role && item.Delegable);
}

internal sealed record Capability(string Code) : IAuthorizationRequirement;

internal sealed class CapabilityHandler(IServiceScopeFactory scopes) : AuthorizationHandler<Capability>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, Capability requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return;

        // AuthorizeView can run concurrently in a long-lived interactive circuit.
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        AccessDirectory directory = scope.ServiceProvider.GetRequiredService<AccessDirectory>();
        if (await directory.CanAsync(context.User, requirement.Code, CancellationToken.None))
            context.Succeed(requirement);
    }
}
