using System.Text;

namespace Craft.Documents.Management;

public sealed record DocumentPreview(string Text, bool Truncated)
{
    /// <summary>Read a bounded UTF-8 preview from authorized content. Render as escaped text.</summary>
    public static async Task<DocumentPreview> ReadAsync(Stream content, string fileName, CancellationToken token = default)
    {
        const int limit = 4096;
        if (Path.GetExtension(fileName).ToLowerInvariant() is not (".md" or ".txt"))
            throw new NotSupportedException("Preview supports UTF-8 text and Markdown.");

        using StreamReader reader = new(content, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false,
            leaveOpen: true);
        char[] buffer = new char[limit + 1];
        int length = await reader.ReadBlockAsync(buffer.AsMemory(), token);
        int count = Math.Min(length, limit);
        if (count > 0 && char.IsHighSurrogate(buffer[count - 1]))
            count--;

        return new(new string(buffer, 0, count).TrimStart('\uFEFF'), length > limit);
    }
}
