namespace Craft.AspNetCore.Authorization;

public enum CrudOperation
{
    Read,
    Create,
    Update,
    Delete,
    Restore
}

/// <summary>Identifies the operation exposed by an MVC action without imposing an authorization policy.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = true)]
public sealed class CrudActionAttribute(CrudOperation operation) : Attribute
{
    public CrudOperation Operation { get; } = operation;
}
