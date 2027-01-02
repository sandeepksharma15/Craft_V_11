using System.Text.RegularExpressions;

namespace Craft.Search.Advanced;

public sealed record SearchFragment(string Text, bool Matched);

public static class SearchHighlight
{
    /// <summary>Return plain text fragments. Render through normal escaped text bindings.</summary>
    public static IEnumerable<SearchFragment> Split(string title, IEnumerable<string> queries)
    {
        HashSet<string> terms = queries.SelectMany(query => Words(query).Select(word => word.Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int offset = 0;
        foreach (Match match in Words(title))
        {
            if (!terms.Contains(match.Value))
                continue;

            if (offset < match.Index)
                yield return new(title[offset..match.Index], false);
            yield return new(match.Value, true);
            offset = match.Index + match.Length;
        }
        if (offset < title.Length)
            yield return new(title[offset..], false);
    }

    private static MatchCollection Words(string text)
        => Regex.Matches(text, @"[\p{L}\p{Nd}]+", RegexOptions.NonBacktracking);
}
