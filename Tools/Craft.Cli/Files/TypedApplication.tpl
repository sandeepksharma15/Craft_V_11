using Application;
using Contracts;
using DomainRow = global::__Namespace__.__Entity__;

namespace CraftModules.__Module__;

public sealed partial class __Entity__Service(IEntityRepository<DomainRow> repository)
    : ModuleService<__Entity__Dto, __Entity__Draft>
{
    private static __Entity__Dto Project(DomainRow row) => new(row.Id, row.Revision, __Values__);

    public override async Task<__Entity__Dto?> FindAsync(Owner owner, long id, CancellationToken token)
    {
        DomainRow? row = await repository.FindAsync(owner, id, token);
        return row is null ? null : Project(row);
    }

    public override bool Supports(RecordQuery query)
        => query.Name is null && query.Category is null && query.Sort is null or __SortNames__;

    public override async Task<RecordPage<__Entity__Dto>> ListAsync(Owner owner, RecordQuery query, CancellationToken token)
    {
        RecordPage<DomainRow> page = await repository.ListAsync(owner, query, token);
        return new(page.Items.Select(Project).ToArray(), page.Total);
    }

    public override async Task<(Outcome Status, __Entity__Dto? Item)> SaveAsync(Owner owner, long id, long revision,
        __Entity__Draft? draft, CancellationToken token)
    {
        if (id < 0 || revision < 0 || (id == 0) != (revision == 0) || (draft is null && id == 0)
            || draft is not null && Validate(draft).Count > 0)
            return (Outcome.Invalid, null);

        DomainRow? row = id == 0 ? new DomainRow { Id = Random.Shared.NextInt64(1, long.MaxValue) }
            : await repository.FindAsync(owner, id, token);
        if (row is null)
            return (Outcome.Missing, null);

        if (row.Revision != revision)
            return (Outcome.Conflict, null);

        if (draft is not null)
        {
__Assign__
            bool valid = true;
            CheckRules(row, ref valid);
            if (!valid)
                return (Outcome.Invalid, null);

            row.Revision++;
        }

        Outcome result = await repository.CommitAsync(owner, row, draft is null, token);
        return (result, result == Outcome.Saved ? Project(row) : null);
    }

    partial void CheckRules(DomainRow row, ref bool valid);
}
