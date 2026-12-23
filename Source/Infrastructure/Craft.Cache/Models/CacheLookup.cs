namespace Craft.Cache;

/// <summary>Found distinguishes an absent entry from a cached null or default value.</summary>
public readonly record struct CacheLookup<T>(bool Found, T? Value);
