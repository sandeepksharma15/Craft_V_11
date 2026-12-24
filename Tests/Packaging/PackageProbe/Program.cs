using Craft.Blazor;
using Craft.Generated;
using Craft.Permissions;

ExpressionSerializer<ProbeBook> serializer = new();
Expression<Func<ProbeBook, bool>> predicate = serializer.Deserialize("Id > 0");

if (!predicate.Compile()(new ProbeBook(1)) || predicate.Compile()(new ProbeBook(0)))
    throw new InvalidOperationException("Transitive Craft.Expressions imports or predicate failed.");

if (ProbePermissions.Read != "packageprobe.read"
    || GeneratedPermissionCatalog.Definitions.Single().Code != ProbePermissions.Read)
    throw new InvalidOperationException("The packaged permission generator did not emit the expected catalog.");

Console.WriteLine($"Packaged analyzer, transitive imports and {typeof(BrowserHttpMessageHandler).Name} verified.");

public sealed record ProbeBook(int Id);

[PermissionResource("packageprobe", "Read")]
public static partial class ProbePermissions;
