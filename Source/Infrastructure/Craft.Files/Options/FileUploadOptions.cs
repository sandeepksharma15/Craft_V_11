namespace Craft.Files;

public sealed class FileUploadOptions
{
    public Dictionary<string, UploadTypeOptions> UploadTypes { get; set; } = new(StringComparer.Ordinal);

    internal static bool IsValid(FileUploadOptions options)
        => options.UploadTypes is { Count: > 0 }
            && options.UploadTypes.All(pair => FileNames.IsUploadType(pair.Key)
                && pair.Value is not null && UploadTypeOptions.IsValid(pair.Value));
}

public sealed class UploadTypeOptions
{
    public long MaximumBytes { get; set; } = 10 * 1024 * 1024;

    public List<string> AllowedExtensions { get; set; } = [];

    internal static bool IsValid(UploadTypeOptions options)
        => options.MaximumBytes is > 0 and <= 1024L * 1024 * 1024 * 1024
            && options.AllowedExtensions is { Count: > 0 }
            && options.AllowedExtensions.All(FileNames.IsExtension);
}
