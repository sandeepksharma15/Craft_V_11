using System.ComponentModel.DataAnnotations;
using Contracts;
using Domain;

namespace Application;

public sealed record Owner(string Scope, string Account, long? ParentId = null);

public interface IRecordRepository
{
    Task<RecordPage<BusinessRecord>> ListAsync(Owner owner, RecordQuery query, CancellationToken token);
    Task<BusinessRecord?> FindAsync(Owner owner, long id, CancellationToken token);
    Task<bool> CommitAsync(BusinessRecord row, bool delete, CancellationToken token);
}

public enum Outcome { Saved, Invalid, Missing, Conflict }

public abstract class ModuleService<TDto, TDraft> where TDraft : class
{
    public abstract Task<TDto?> FindAsync(Owner owner, long id, CancellationToken token);
    public abstract bool Supports(RecordQuery query);
    public abstract Task<RecordPage<TDto>> ListAsync(Owner owner, RecordQuery query, CancellationToken token);
    public abstract Task<(Outcome Status, TDto? Item)> SaveAsync(Owner owner, long id, long revision,
        TDraft? draft, CancellationToken token);

    public static Dictionary<string, string[]> Validate(TDraft draft)
    {
        List<ValidationResult> errors = [];
        Validator.TryValidateObject(draft, new ValidationContext(draft), errors, true);
        return errors.SelectMany(error => error.MemberNames.DefaultIfEmpty(""),
            (error, field) => (field, message: error.ErrorMessage ?? "Invalid value."))
            .GroupBy(item => item.field)
            .ToDictionary(group => group.Key, group => group.Select(item => item.message).ToArray());
    }
}

public abstract class RecordService<TDto, TDraft>(string module, IRecordRepository repository)
    : ModuleService<TDto, TDraft>
    where TDto : class
    where TDraft : class, IRecordDraft
{
    protected abstract TDto Project(BusinessRecord row);

    public override async Task<TDto?> FindAsync(Owner owner, long id, CancellationToken token)
    {
        BusinessRecord? row = await repository.FindAsync(owner, id, token);
        return row is null ? null : Project(row);
    }

    public override bool Supports(RecordQuery query) => query.Sort is null or "Name" or "Category" or "Active";

    public override async Task<RecordPage<TDto>> ListAsync(Owner owner, RecordQuery query, CancellationToken token)
    {
        RecordPage<BusinessRecord> page = await repository.ListAsync(owner, query, token);
        return new(page.Items.Select(Project).ToArray(), page.Total);
    }

    public override async Task<(Outcome Status, TDto? Item)> SaveAsync(Owner owner, long id, long revision,
        TDraft? draft, CancellationToken token)
    {
        if (id < 0 || revision < 0 || (id == 0) != (revision == 0) || (draft is null && id == 0))
            return (Outcome.Invalid, default);

        if (draft is not null && Validate(draft).Count > 0)
            return (Outcome.Invalid, default);

        BusinessRecord? row = id == 0 ? BusinessRecord.Create(module, owner.Scope, owner.Account)
            : await repository.FindAsync(owner, id, token);

        if (row is null)
            return (Outcome.Missing, default);

        if (row.Revision != revision)
            return (Outcome.Conflict, default);

        if (draft is not null)
            row.Change(draft.Name, draft.Category, draft.UnitPrice, draft.Active);

        return await repository.CommitAsync(row, draft is null, token)
            ? (Outcome.Saved, Project(row)) : (Outcome.Conflict, default);
    }
}
