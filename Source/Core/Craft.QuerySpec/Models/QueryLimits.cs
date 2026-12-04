namespace Craft.QuerySpec;

public sealed record QueryLimits
{
    public int MaximumDepth { get; init; } = 5;

    public int MaximumNodes { get; init; } = 50;

    public int MaximumSortFields { get; init; } = 5;

    public int MaximumValues { get; init; } = 100;

    public int MaximumValueBytes { get; init; } = 4096;

    public int MaximumPageSize { get; init; } = 200;
}
