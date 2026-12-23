using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Craft.Core.Abstractions;

namespace Craft.Files;

internal interface IFilePartition
{
    string GetPartition();
}

internal sealed class GlobalFilePartition : IFilePartition
{
    public string GetPartition() => "global";
}

internal sealed class TenantFilePartition<TKey>(ICurrentTenant<TKey> tenant) : IFilePartition where TKey : notnull
{
    private static readonly UTF8Encoding _strictUtf8 = new(false, true);

    public string GetPartition()
    {
        if (!tenant.IsAvailable || !tenant.TryGetId(out TKey? id))
            throw new InvalidOperationException("A trusted tenant scope is required for tenant files.");

        string typedId = id switch
        {
            int number when number != 0 => "i:" + number.ToString(CultureInfo.InvariantCulture),
            long number when number != 0 => "l:" + number.ToString(CultureInfo.InvariantCulture),
            Guid guid when guid != Guid.Empty => "g:" + guid.ToString("N"),
            string text when !string.IsNullOrWhiteSpace(text) && text.Length <= 256 && !text.Any(char.IsControl)
                => "s:" + text,
            _ => throw new InvalidOperationException("A valid non-default tenant ID is required for tenant files.")
        };

        byte[] bytes = _strictUtf8.GetBytes(typedId);
        return "tenant-" + Convert.ToHexString(SHA256.HashData(bytes));
    }

    public static void EnsureSupported()
    {
        Type type = typeof(TKey);
        if (type != typeof(int) && type != typeof(long) && type != typeof(Guid) && type != typeof(string))
            throw new NotSupportedException("File tenant identifiers must be int, long, Guid or string.");
    }
}
