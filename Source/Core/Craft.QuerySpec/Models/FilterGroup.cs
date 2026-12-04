using System.Text.Json.Serialization;

namespace Craft.QuerySpec;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FilterGroup
{
    public FilterLogic Logic { get; init; }

    public IReadOnlyList<QueryFilter> Filters { get; init; } = [];

    public IReadOnlyList<FilterGroup> Groups { get; init; } = [];
}
