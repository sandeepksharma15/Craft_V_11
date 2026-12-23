using System.Reflection;
using Craft.AspNetCore.Authorization;

namespace Craft.AspNetCore.Tests;

public sealed class CrudActionMetadataTests
{
    [Fact]
    public void OperationMetadata_IsInheritedByOverriddenActions()
    {
        MethodInfo method = typeof(Derived).GetMethod(nameof(Derived.Change))!;
        CrudActionAttribute? operation = method.GetCustomAttribute<CrudActionAttribute>(inherit: true);

        Assert.NotNull(operation);
        Assert.Equal(CrudOperation.Update, operation.Operation);
    }

    private class Base
    {
        [CrudAction(CrudOperation.Update)]
        public virtual void Change() { }
    }

    private sealed class Derived : Base
    {
        public override void Change() { }
    }
}
