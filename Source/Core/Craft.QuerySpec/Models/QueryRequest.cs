using System.Text.Json.Serialization;

namespace Craft.QuerySpec;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QueryRequest
{
    public FilterGroup? Filter { get; init; }

    public IReadOnlyList<QuerySort> Sort { get; init; } = [];

    public long Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public bool IncludeDetails { get; init; }
}
