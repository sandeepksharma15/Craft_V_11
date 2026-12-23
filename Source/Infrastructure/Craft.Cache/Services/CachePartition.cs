using System.Globalization;
using Craft.Core.Abstractions;

namespace Craft.Cache;

internal readonly record struct CachePartition(string? Tenant, string? User)
{
    public static string TenantId<TKey>(ICurrentTenant<TKey> tenant) where TKey : notnull
    {
        if (!tenant.IsAvailable || !tenant.TryGetId(out TKey? id))
            throw new InvalidOperationException("A trusted tenant scope is required for tenant caching.");

        return Format(id);
    }

    public static string UserId<TKey>(ICurrentUser<TKey> user) where TKey : notnull
    {
        if (!user.IsAuthenticated || !user.TryGetId(out TKey? id))
            throw new InvalidOperationException("An authenticated user ID is required for user caching.");

        return Format(id);
    }

    public static void EnsureSupported<TKey>()
    {
        Type type = typeof(TKey);
        if (type != typeof(int) && type != typeof(long) && type != typeof(Guid) && type != typeof(string))
            throw new NotSupportedException("Cache partition identifiers must be int, long, Guid or string.");
    }

    private static string Format<TKey>(TKey id) where TKey : notnull
    {
        if (id is string text)
        {
            CacheKey.ValidateText(text, 256, "id");
            return "s:" + text;
        }

        return id switch
        {
            int number when number != 0 => "i:" + number.ToString(CultureInfo.InvariantCulture),
            long number when number != 0 => "l:" + number.ToString(CultureInfo.InvariantCulture),
            Guid guid when guid != Guid.Empty => "g:" + guid.ToString("N"),
            _ => throw new InvalidOperationException("A non-default cache partition ID is required.")
        };
    }
}
