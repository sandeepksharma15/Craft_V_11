using System.ComponentModel.DataAnnotations;

using Contracts;

namespace CraftModules.__Module__;

public sealed record __Entity__Dto(long Id, long Revision, __Parameters__) : IRecordReference
{
    public __Entity__Draft Edit() => new()
    {
__Copy__
    };
}

public sealed partial class __Entity__Draft : ICreateDraft
{
    public Guid RequestKey { get; set; } = Guid.NewGuid();

__Fields__
}
