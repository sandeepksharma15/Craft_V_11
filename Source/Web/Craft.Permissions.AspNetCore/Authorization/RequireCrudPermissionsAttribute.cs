using System.Reflection;
using Craft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Craft.Permissions;

/// <summary>Maps explicit CRUD action metadata to native permission requirements. Unclassified actions require their own policy.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class RequireCrudPermissionsAttribute(string read, string? create = null,
    string? update = null, string? delete = null) : Attribute, IControllerModelConvention
{
    public string? Restore { get; set; }

    public bool RequireReadForWrites { get; set; }

    public PermissionScope Scope { get; set; }

    public void Apply(ControllerModel controller)
    {
        ArgumentNullException.ThrowIfNull(controller);

        if (!PermissionCatalog.IsCode(read) || (Scope != PermissionScope.None && !PermissionCatalog.IsSingleScope(Scope)))
            throw new InvalidOperationException($"Invalid CRUD permission configuration on {controller.ControllerName}.");

        if (controller.Attributes.OfType<IAllowAnonymous>().Any())
            throw new InvalidOperationException($"CRUD permissions cannot be combined with anonymous access on {controller.ControllerName}.");

        foreach (ActionModel action in controller.Actions)
        {
            if (action.Attributes.OfType<IAllowAnonymous>().Any())
                throw new InvalidOperationException($"CRUD permissions cannot be combined with anonymous access on {action.DisplayName}.");

            CrudActionAttribute? operation = action.Attributes.OfType<CrudActionAttribute>().SingleOrDefault();
            CrudActionAttribute? inherited = action.ActionMethod.GetBaseDefinition().GetCustomAttribute<CrudActionAttribute>();
            if (operation is not null && inherited is not null && operation.Operation != inherited.Operation)
                throw new InvalidOperationException($"Cannot reclassify the inherited CRUD operation on {action.DisplayName}.");

            operation = inherited ?? operation;
            if (operation is null)
            {
                if (!action.Attributes.Any(attribute => attribute is RequirePermissionAttribute or RequireCraftRoleAttribute))
                    throw new InvalidOperationException($"Declare a permission or role on unclassified action {action.DisplayName}.");

                continue;
            }

            string? code = operation.Operation switch
            {
                CrudOperation.Read => read,
                CrudOperation.Create => create,
                CrudOperation.Update => update,
                CrudOperation.Delete => delete,
                CrudOperation.Restore => Restore ?? update,
                _ => null
            };

            if (!PermissionCatalog.IsCode(code))
                throw new InvalidOperationException($"Missing or invalid {operation.Operation} permission on {action.DisplayName}.");

            foreach (SelectorModel selector in action.Selectors)
            {
                selector.EndpointMetadata.Add(new RequirePermissionAttribute(code!, Scope));

                if (RequireReadForWrites && operation.Operation != CrudOperation.Read && code != read)
                    selector.EndpointMetadata.Add(new RequirePermissionAttribute(read, Scope));
            }
        }
    }
}
