namespace Craft.Search.Advanced;

public sealed record SearchFacet(string Field, string Value, int Count);

public static class Facets
{
    /// <summary>Count only authorized hits, before trimming the display page.</summary>
    public static IReadOnlyList<SearchFacet> Count(IEnumerable<SearchHit> authorized)
        => authorized.SelectMany(hit => hit.Fields)
            .GroupBy(pair => (pair.Key, pair.Value))
            .Select(group => new SearchFacet(group.Key.Key, group.Key.Value, group.Count()))
            .OrderBy(facet => facet.Field, StringComparer.Ordinal)
            .ThenByDescending(facet => facet.Count)
            .ThenBy(facet => facet.Value, StringComparer.Ordinal).ToArray();
}
