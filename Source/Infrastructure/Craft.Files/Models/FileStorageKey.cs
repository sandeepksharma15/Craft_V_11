namespace Craft.Files;

/// <summary>A server-generated opaque file identity within an isolated storage partition.</summary>
public sealed record FileStorageKey
{
    internal FileStorageKey(string partition, Guid id)
    {
        Partition = partition;
        Id = id;
    }

    public string Partition { get; }

    public Guid Id { get; }
}
