using System.ComponentModel.DataAnnotations;
using Contracts;

namespace CraftModules.__Entity__;

public sealed record __Entity__Dto(long Id, long Revision, __Parameters__) : IRecordReference
{
    public __Entity__Draft Edit() => new()
    {
__Copy__
    };
}

public sealed class __Entity__Draft : IRecordDraft, IValidatableObject
{
    public Guid RequestKey { get; set; } = Guid.NewGuid();

__Fields__

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (decimal.Round(UnitPrice, 2) != UnitPrice)
            yield return new ValidationResult("Use at most two decimal places.", [nameof(UnitPrice)]);
    }
}
