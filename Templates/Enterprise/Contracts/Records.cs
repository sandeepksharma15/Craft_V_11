namespace Contracts;

public sealed record RecordQuery(int Page = 1, int Size = 20, string? Search = null,
    string? Name = null, string? Category = null, string? Sort = null, bool Descending = false);

public sealed record RecordPage<T>(T[] Items, long Total);

public interface IRecordDraft
{
    string Name { get; }
    string Category { get; }
    decimal UnitPrice { get; }
    bool Active { get; }
}
