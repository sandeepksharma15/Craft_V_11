using System.Text;

namespace Craft.Files;

internal static class FileNames
{
    private static readonly UTF8Encoding _strictUtf8 = new(false, true);

    public static bool IsName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name is "." or ".."
            || name.EndsWith('.') || name.EndsWith(' ') || name.Any(character =>
                char.IsControl(character) || char.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.Format
                || "\\/:\"*?<>|".Contains(character)))
            return false;

        try
        {
            return _strictUtf8.GetByteCount(name) <= 255;
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    public static bool IsUploadType(string? name)
        => name is { Length: > 0 and <= 64 }
            && name.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    public static bool IsExtension(string? extension)
        => extension is { Length: > 1 and <= 17 } && extension[0] == '.'
            && extension.Skip(1).All(char.IsAsciiLetterOrDigit);
}
