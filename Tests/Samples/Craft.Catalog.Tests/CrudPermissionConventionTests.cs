using System.Reflection;
using Craft.AspNetCore.Authorization;
using Craft.Controllers;
using Craft.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Craft.Catalog.Tests;

public sealed class CrudPermissionConventionTests
{
    [Theory]
    [InlineData(CrudOperation.Read, "orders.read")]
    [InlineData(CrudOperation.Create, "orders.create")]
    [InlineData(CrudOperation.Update, "orders.update")]
    [InlineData(CrudOperation.Delete, "orders.delete")]
    [InlineData(CrudOperation.Restore, "orders.restore")]
    public void Apply_UsesExplicitOperationForEverySelector(CrudOperation operation, string permission)
    {
        ControllerModel controller = Model([new CrudActionAttribute(operation)]);
        RequireCrudPermissionsAttribute policy = new("orders.read", "orders.create", "orders.update", "orders.delete")
        {
            Restore = "orders.restore",
            Scope = PermissionScope.Tenant,
            RequireReadForWrites = true
        };

        policy.Apply(controller);

        foreach (SelectorModel selector in controller.Actions.Single().Selectors)
        {
            PermissionRequirement[] requirements = Requirements(selector);
            Assert.Contains(requirements, requirement => requirement.Code == permission);
            Assert.Contains(requirements, requirement => requirement.Code == "orders.read");
            Assert.Equal(operation == CrudOperation.Read ? 1 : 2, requirements.Length);
            Assert.All(requirements, requirement => Assert.Equal(PermissionScope.Tenant, requirement.Scope));
        }
    }

    [Fact]
    public void Apply_ReadOnlyAndIndependentWritesDoNotRequireUnusedCodes()
    {
        ControllerModel read = Model([new CrudActionAttribute(CrudOperation.Read)]);
        new RequireCrudPermissionsAttribute("orders.read").Apply(read);
        Assert.Equal("orders.read", Assert.Single(Requirements(read.Actions[0].Selectors[0])).Code);

        ControllerModel restore = Model([new CrudActionAttribute(CrudOperation.Restore)]);
        new RequireCrudPermissionsAttribute("orders.read", update: "orders.update").Apply(restore);
        PermissionRequirement requirement = Assert.Single(Requirements(restore.Actions[0].Selectors[0]));
        Assert.Equal("orders.update", requirement.Code);
        Assert.Equal(PermissionScope.None, requirement.Scope);

        ControllerModel same = Model([new CrudActionAttribute(CrudOperation.Create)]);
        new RequireCrudPermissionsAttribute("orders.read", "orders.read") { RequireReadForWrites = true }.Apply(same);
        Assert.Single(Requirements(same.Actions[0].Selectors[0]));
    }

    [Theory]
    [InlineData(CrudOperation.Create)]
    [InlineData(CrudOperation.Update)]
    [InlineData(CrudOperation.Delete)]
    [InlineData(CrudOperation.Restore)]
    [InlineData((CrudOperation)999)]
    public void Apply_RejectsUnmappedOperations(CrudOperation operation)
    {
        ControllerModel controller = Model([new CrudActionAttribute(operation)]);
        RequireCrudPermissionsAttribute policy = new("orders.read");

        Assert.Throws<InvalidOperationException>(() => policy.Apply(controller));
    }

    [Fact]
    public void Apply_EnforcesBaseOperationWhenActionIsOverridden()
    {
        RequireCrudPermissionsAttribute policy = new("orders.read", update: "orders.update");
        MethodInfo inherited = typeof(OverridingController).GetMethod(nameof(OverridingController.Change))!;
        ControllerModel controller = Model([], method: inherited);

        policy.Apply(controller);

        Assert.Equal("orders.update", Assert.Single(Requirements(controller.Actions[0].Selectors[0])).Code);

        MethodInfo reclassified = typeof(ReclassifiedController).GetMethod(nameof(ReclassifiedController.Change))!;
        ControllerModel invalid = Model([new CrudActionAttribute(CrudOperation.Read)], method: reclassified);
        Assert.Throws<InvalidOperationException>(() => policy.Apply(invalid));
    }

    [Fact]
    public void Apply_RejectsInvalidConfigurationAndAnonymousAccess()
    {
        ControllerModel controller = Model([new CrudActionAttribute(CrudOperation.Read)]);

        Assert.Throws<ArgumentNullException>(() => new RequireCrudPermissionsAttribute("orders.read").Apply(null!));
        Assert.Throws<InvalidOperationException>(() => new RequireCrudPermissionsAttribute("INVALID").Apply(controller));
        Assert.Throws<InvalidOperationException>(() => new RequireCrudPermissionsAttribute("orders.read")
        {
            Scope = PermissionScope.Application | PermissionScope.Tenant
        }.Apply(controller));
        Assert.Throws<InvalidOperationException>(() => new RequireCrudPermissionsAttribute("orders.read", "INVALID")
            .Apply(Model([new CrudActionAttribute(CrudOperation.Create)])));
        Assert.Throws<InvalidOperationException>(() => new RequireCrudPermissionsAttribute("orders.read")
            .Apply(Model([new CrudActionAttribute(CrudOperation.Read)], [new AllowAnonymousAttribute()])));
        Assert.Throws<InvalidOperationException>(() => new RequireCrudPermissionsAttribute("orders.read")
            .Apply(Model([new CrudActionAttribute(CrudOperation.Read), new AllowAnonymousAttribute()])));
    }

    [Fact]
    public void Apply_CustomActionsRequireExplicitPermissionOrRole()
    {
        RequireCrudPermissionsAttribute policy = new("orders.read");
        Assert.Throws<InvalidOperationException>(() => policy.Apply(Model([])));
        Assert.Throws<InvalidOperationException>(() => policy.Apply(Model([new AuthorizeAttribute()])));

        ControllerModel explicitPermission = Model([new RequirePermissionAttribute("orders.approve")]);
        policy.Apply(explicitPermission);
        Assert.Empty(Requirements(explicitPermission.Actions[0].Selectors[0]));

        ControllerModel explicitRole = Model([new RequireCraftRoleAttribute("orders.manager")]);
        policy.Apply(explicitRole);
        Assert.Empty(Requirements(explicitRole.Actions[0].Selectors[0]));

        Assert.Throws<InvalidOperationException>(() => policy.Apply(Model([new RequirePermissionAttribute("orders.approve"), new AllowAnonymousAttribute()])));
    }

    [Theory]
    [InlineData(typeof(EntityReadController<,,>), 5)]
    [InlineData(typeof(EntityController<,,,,>), 6)]
    [InlineData(typeof(SoftDeleteEntityController<,,,,>), 3)]
    [InlineData(typeof(QueryReadController<,,>), 3)]
    [InlineData(typeof(QueryEntityController<,,,,>), 3)]
    [InlineData(typeof(QuerySoftDeleteEntityController<,,,,>), 3)]
    public void BaseControllers_AllHttpActionsHaveCorrectOperationMetadata(Type controller, int count)
    {
        Dictionary<string, CrudOperation> operations = new(StringComparer.Ordinal)
        {
            ["AnyAsync"] = CrudOperation.Read,
            ["CountAsync"] = CrudOperation.Read,
            ["ExistsAsync"] = CrudOperation.Read,
            ["GetAsync"] = CrudOperation.Read,
            ["GetPageAsync"] = CrudOperation.Read,
            ["GetDeletedAsync"] = CrudOperation.Read,
            ["SearchAsync"] = CrudOperation.Read,
            ["QueryCountAsync"] = CrudOperation.Read,
            ["QueryAnyAsync"] = CrudOperation.Read,
            ["CreateAsync"] = CrudOperation.Create,
            ["CreateBatchAsync"] = CrudOperation.Create,
            ["UpdateAsync"] = CrudOperation.Update,
            ["UpdateBatchAsync"] = CrudOperation.Update,
            ["DeleteAsync"] = CrudOperation.Delete,
            ["DeleteBatchAsync"] = CrudOperation.Delete,
            ["RestoreAsync"] = CrudOperation.Restore,
            ["RestoreBatchAsync"] = CrudOperation.Restore
        };

        MethodInfo[] actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any()).ToArray();

        Assert.Equal(count, actions.Length);
        foreach (MethodInfo action in actions)
            Assert.Equal(operations[action.Name], action.GetCustomAttribute<CrudActionAttribute>()!.Operation);
    }

    private static ControllerModel Model(IReadOnlyList<object> actionAttributes,
        IReadOnlyList<object>? controllerAttributes = null, MethodInfo? method = null)
    {
        ControllerModel controller = new(typeof(CrudPermissionConventionTests).GetTypeInfo(), controllerAttributes ?? [])
        {
            ControllerName = "Probe"
        };
        method ??= typeof(CrudPermissionConventionTests).GetMethod(nameof(Apply_CustomActionsRequireExplicitPermissionOrRole))!;
        ActionModel action = new(method, actionAttributes)
        {
            Controller = controller,
            ActionName = "ProbeAction"
        };

        action.Selectors.Add(new SelectorModel());
        action.Selectors.Add(new SelectorModel());
        controller.Actions.Add(action);
        return controller;
    }

    private static PermissionRequirement[] Requirements(SelectorModel selector)
        => selector.EndpointMetadata.OfType<IAuthorizationRequirementData>()
            .SelectMany(metadata => metadata.GetRequirements()).OfType<PermissionRequirement>().ToArray();

    private class OperationController
    {
        [CrudAction(CrudOperation.Update)]
        public virtual void Change() { }
    }

    private sealed class OverridingController : OperationController
    {
        public override void Change() { }
    }

    private sealed class ReclassifiedController : OperationController
    {
        [CrudAction(CrudOperation.Read)]
        public override void Change() { }
    }
}
