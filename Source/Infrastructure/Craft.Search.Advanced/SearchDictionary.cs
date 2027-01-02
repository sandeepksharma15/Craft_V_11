using System.Globalization;
using System.Text.RegularExpressions;

namespace Craft.Search.Advanced;

/// <summary>Host-defined synonym groups. Expand plain queries only, keeping provider operators intact.</summary>
public sealed class SearchDictionary
{
    private readonly Dictionary<string, Dictionary<string, string[]>> _languages = new(StringComparer.OrdinalIgnoreCase);

    public SearchDictionary Add(string language, params string[] group)
    {
        string name = CultureInfo.GetCultureInfo(language).Name;
        if (group.Length is < 2 or > 8 || group.Any(term => string.IsNullOrWhiteSpace(term) ||
            term.Length > 64 || !Regex.IsMatch(term, @"\A[\p{L}\p{Nd}]+\z") || term.Equals("OR", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Use two to eight individual words per group.");

        if (!_languages.TryGetValue(name, out Dictionary<string, string[]>? words))
            _languages[name] = words = new(StringComparer.Create(CultureInfo.GetCultureInfo(name), true));

        foreach (string term in group)
            words[term] = [.. group];

        return this;
    }

    public IReadOnlyList<string> Expand(string text, string language)
    {
        CultureInfo culture = CultureInfo.GetCultureInfo(language);
        List<string> variants = [text];
        if ((!_languages.TryGetValue(culture.Name, out Dictionary<string, string[]>? words) &&
            !_languages.TryGetValue(culture.Parent.Name, out words)) ||
            !Regex.IsMatch(text, @"\A[\p{L}\p{Nd} ]+\z") || text.Split(' ').Contains("OR", StringComparer.OrdinalIgnoreCase))
            return variants;

        string[] terms = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < terms.Length; i++)
        {
            if (!words.TryGetValue(terms[i], out string[]? alternatives))
                continue;

            foreach (string alternative in alternatives)
            {
                string[] copy = [.. terms];
                copy[i] = alternative;
                string variant = string.Join(' ', copy);
                if (variant.Length <= 200 && !variants.Contains(variant, StringComparer.OrdinalIgnoreCase))
                    variants.Add(variant);
                if (variants.Count == 8)
                    return variants;
            }
        }

        return variants;
    }
}
