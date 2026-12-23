using System.Text.Json;
using Craft.Permissions.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Craft.Permissions.Tests;

public sealed class CatalogTests
{
    [Fact]
    public void Bitmap_IsDeterministicCompactAndRejectsUnexpectedCatalogOrEncoding()
    {
        PermissionDefinition[] definitions = [.. Enumerable.Range(0, 100).Select(i => new PermissionDefinition($"items.action{i}", $"Action {i}"))];
        PermissionCatalog catalog = new(definitions);
        PermissionCatalog reversed = new(definitions.Reverse());
        Assert.Equal(catalog.Version, reversed.Version);
        PermissionSnapshot snapshot = catalog.Snapshot(PermissionScope.Tenant, "revision", ["items.action99", "items.action0"]);
        Assert.Equal(18, snapshot.Bits.Length); // 102 bits (including built-ins).
        Assert.True(reversed.HasPermission(snapshot, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot, "items.action1", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot, "items.action99", PermissionScope.Application));
        Assert.False(catalog.HasPermission(snapshot with { Bits = "bad" }, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot with { Bits = snapshot.Bits[..^1] + "!" }, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot with { Version = "wrong" }, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot with { Bits = snapshot.Bits[..^1] + "_" }, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(null, "items.action99", PermissionScope.Tenant));
        Assert.False(catalog.HasPermission(snapshot, "unknown", PermissionScope.Tenant));
        Assert.True(JsonSerializer.Deserialize<PermissionSnapshot>(JsonSerializer.Serialize(snapshot)) == snapshot);
        PermissionCatalog withRole = new(definitions, [new("operator", "Operator", PermissionScope.Tenant, ["items.action99"])]);
        Assert.NotEqual(catalog.Version, withRole.Version);
        Assert.Equal(catalog.WireVersion, withRole.WireVersion);
        Assert.True(withRole.HasPermission(snapshot, "items.action99", PermissionScope.Tenant));
    }

    [Fact]
    public void Catalog_RejectsDuplicateReservedUnknownAndInvalidDefinitions()
    {
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("X", "Invalid")]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("x", "Valid"), new("x", "Duplicate")]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new(PermissionCatalog.ManageRoles, "Override")]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("x", "X", Scopes: PermissionScope.None)]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([], [new("tenant.x", "Invalid", PermissionScope.Tenant, [])]));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([], [new("x", "Invalid", PermissionScope.Tenant, ["missing"])]));
        PermissionCatalog catalog = new([new("x", "X", Scopes: PermissionScope.Platform)]);
        Assert.Throws<ArgumentException>(() => catalog.Snapshot(PermissionScope.Tenant, "r", ["x"]));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Snapshot(PermissionScope.None, "r", []));
        Assert.Throws<ArgumentException>(() => new PermissionCatalog([new("x", "X", Scopes: PermissionScope.Platform)],
            [new("x", "Invalid", PermissionScope.Tenant, ["x"])]));
    }

    [Fact]
    public void Generator_ProducesConstantsAndCatalogAndRejectsDuplicates()
    {
        GeneratorRunResult valid = RunGenerator("""
            using Craft.Permissions;
            namespace Demo;
            [PermissionResource("orders", "Read", "Approve", Group = "Orders")]
            public static partial class Orders;
            """);
        Assert.Empty(valid.Diagnostics);
        Assert.Contains(valid.GeneratedSources, source => source.SourceText.ToString().Contains("const string Approve = \"orders.approve\""));
        Assert.Contains(valid.GeneratedSources, source => source.SourceText.ToString().Contains("PermissionDefinition(\"orders.read\""));
        GeneratorRunResult invalid = RunGenerator("""
            using Craft.Permissions;
            [PermissionResource("orders", "Read", "READ")]
            public static partial class Orders;
            [PermissionResource("invalid", "Read")]
            public class Invalid;
            """);
        Assert.Equal(2, invalid.Diagnostics.Count(diagnostic => diagnostic.Id == "CRAFTPERM001"));
    }

    private static GeneratorRunResult RunGenerator(string source)
    {
        string[] assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        var references = assemblies.Select(path => MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(PermissionCatalog).Assembly.Location));
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratorTest",
            [CSharpSyntaxTree.ParseText(source)], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new PermissionGenerator()).RunGenerators(compilation,
            TestContext.Current.CancellationToken);
        return Assert.Single(driver.GetRunResult().Results);
    }
}
