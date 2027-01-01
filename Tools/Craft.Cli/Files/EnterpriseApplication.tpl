using Application;
using Domain;

namespace CraftModules.__Entity__;

public interface I__Entity__Repository : IRecordRepository { }

public sealed class __Entity__Service(I__Entity__Repository repository)
    : RecordService<__Entity__Dto, __Entity__Draft>(__Entity__Definition.Key, repository)
{
    protected override __Entity__Dto Project(BusinessRecord row)
        => new(row.Id, row.Revision, row.Name, row.Category, row.PriceCents / 100m, row.Active);
}
