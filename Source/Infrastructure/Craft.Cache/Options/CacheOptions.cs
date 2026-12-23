namespace Craft.Cache;

public sealed class CacheOptions
{
    public static TimeSpan MaximumExpiration => TimeSpan.FromDays(30);

    public TimeSpan DefaultExpiration { get; set; } = TimeSpan.FromMinutes(5);

    public int MaximumEntryBytes { get; set; } = 1024 * 1024;

    internal static bool IsValid(CacheOptions options)
        => options.DefaultExpiration > TimeSpan.Zero && options.DefaultExpiration <= MaximumExpiration
            && options.MaximumEntryBytes is > 0 and <= 16 * 1024 * 1024;
}
