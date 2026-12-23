using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Craft.Cache;

internal static class CacheKey
{
    private static readonly UTF8Encoding _utf8 = new(false, true);

    public static string Create<T>(string applicationNamespace, CachePartition partition, string key)
    {
        ValidateText(key, 512, nameof(key));

        string?[] components = [applicationNamespace, partition.Tenant, partition.User, typeof(T).AssemblyQualifiedName, key];
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(components);

        return "craft:cache:v1:" + Convert.ToHexString(SHA256.HashData(bytes));
    }

    public static void ValidateText(string value, int maximumLength, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Length, maximumLength, parameterName);
        // Reject malformed UTF-16 instead of letting replacement characters alias distinct keys.
        _ = _utf8.GetByteCount(value);
    }
}
