namespace Craft.QuerySpec;

public static class QueryFunctions
{
    /// <summary>A database-only LIKE marker. A null escape uses backslash; execution in memory is unsupported.</summary>
    public static bool Like(string? value, string pattern, string? escapeCharacter = null)
        => throw new NotSupportedException("LIKE must be executed by a relational query repository.");

    internal static bool IsValidPattern(string pattern, string? escapeCharacter)
    {
        char escape = (escapeCharacter ?? "\\")[0];
        int trailing = 0;
        for (int index = pattern.Length - 1; index >= 0 && pattern[index] == escape; index--)
            trailing++;

        return trailing % 2 == 0;
    }

    internal static bool IsValidEscape(string? escapeCharacter)
        => escapeCharacter is null || (escapeCharacter.Length == 1 && !char.IsSurrogate(escapeCharacter[0]));
}
