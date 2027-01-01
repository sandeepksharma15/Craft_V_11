namespace Contracts;

public sealed record RecordQuery(int Page = 1, int Size = 20, string? Search = null,
    string? Name = null, string? Category = null, string? Sort = null, bool Descending = false);

public sealed record RecordPage<T>(T[] Items, long Total)
{
    public static RecordPage<T> FromWindow(T[] items, long count, RecordQuery query)
    {
        long offset = (query.Page - 1L) * query.Size;
        return new(items, items.Length == 0 ? count : Math.Max(count, offset + items.Length));
    }
}

public interface ICreateDraft
{
    Guid RequestKey { get; set; }
}

public interface IRecordReference
{
    long Id { get; }
}

public interface IRecordDraft : ICreateDraft
{
    string Name { get; }
    string Category { get; }
    decimal UnitPrice { get; }
    bool Active { get; }
}
