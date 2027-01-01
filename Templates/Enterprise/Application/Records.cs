using System.ComponentModel.DataAnnotations;
using Contracts;
using Domain;

namespace Application;

public sealed record Owner(string Scope, string Account);

public interface IRecordRepository
{
    Task<RecordPage<BusinessRecord>> ListAsync(Owner owner, RecordQuery query, CancellationToken token);
    Task<BusinessRecord?> FindAsync(Owner owner, long id, CancellationToken token);
    Task<bool> CommitAsync(BusinessRecord row, bool delete, CancellationToken token);
}

public enum Outcome { Saved, Invalid, Missing, Conflict }

public abstract class RecordService<TDto, TDraft>(string module, IRecordRepository repository)
    where TDraft : class, IRecordDraft
{
    protected abstract TDto Project(BusinessRecord row);

    public static Dictionary<string, string[]> Validate(TDraft draft)
    {
        List<ValidationResult> errors = [];
        Validator.TryValidateObject(draft, new ValidationContext(draft), errors, true);
        return errors.SelectMany(error => error.MemberNames.DefaultIfEmpty(""),
            (error, field) => (field, message: error.ErrorMessage ?? "Invalid value."))
            .GroupBy(item => item.field)
            .ToDictionary(group => group.Key, group => group.Select(item => item.message).ToArray());
    }

    public async Task<RecordPage<TDto>> ListAsync(Owner owner, RecordQuery query, CancellationToken token)
    {
        RecordPage<BusinessRecord> page = await repository.ListAsync(owner, query, token);
        return new(page.Items.Select(Project).ToArray(), page.Total);
    }

    public async Task<(Outcome Status, TDto? Item)> SaveAsync(Owner owner, long id, long revision,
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
