using System.ComponentModel.DataAnnotations;

namespace CraftModules.__Module__;

public sealed record __Entity__Dto(long Id, long Revision, __Parameters__)
{
    public __Entity__Draft Edit() => new()
    {
__Copy__
    };
}

public sealed partial class __Entity__Draft
{
__Fields__
}
