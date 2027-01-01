using System.Security.Cryptography;
using System.Text;

namespace Craft.Cli;

internal static class Output
{
    private const string Manifest = ".craft-files";

    private static string Digest(string content)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content.ReplaceLineEndings("\n"))));

    internal static string Inventory(Dictionary<string, string> files)
        => string.Concat(files.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{Digest(pair.Value)} {pair.Key}\n"));

    internal static string Read(string directory, string file)
    {
        var info = new FileInfo(Path.Combine(directory, file));
        if (!info.Exists || info.LinkTarget is not null)
            throw new ArgumentException($"Missing or linked generated file {file}.");

        return File.ReadAllText(info.FullName).ReplaceLineEndings("\n");
    }

    internal static void Write(string destination, Dictionary<string, string> files, bool regenerate, bool preview, Collection[]? tables)
    {
        string prefix = "Upgrade" + Path.GetFileName(destination);
        string[] migrations = [prefix + "V2.cs", prefix + "V3.cs"];
        var additions = new HashSet<string>();
        if (regenerate)
        {
            if (new DirectoryInfo(destination).LinkTarget is not null)
                throw new ArgumentException("Cannot regenerate through a directory link.");

            string manifest = Read(destination, Manifest);
            foreach (string upgrade in migrations)
            {
                if (tables is null || !files.ContainsKey(upgrade) || manifest.Contains(" " + upgrade + "\n", StringComparison.Ordinal))
                    continue;

                if (Directory.EnumerateFileSystemEntries(destination)
                    .Any(path => string.Equals(Path.GetFileName(path), upgrade, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"Refusing to replace existing {upgrade}.");

                additions.Add(upgrade);
            }

            Dictionary<string, string> current = files.Keys.Where(file => !additions.Contains(file))
                .ToDictionary(file => file, file => Read(destination, file));
            SchemaUpgrade.Verify(manifest, Inventory(current), tables,
                current.GetValueOrDefault(Path.GetFileName(destination) + "Rules.cs"));

            string migration = "Create" + Path.GetFileName(destination) + ".cs";
            if (current.TryGetValue(migration, out string? sql) && sql != files[migration]
                || migrations.Any(file => current.TryGetValue(file, out string? step) && step != files[file]))
                throw new ArgumentException("Migration changed. Create a separate migration and reconcile manually.");
        }

        if (preview)
            return;

        files.Add(Manifest, SchemaUpgrade.Header(tables) + Inventory(files));
        string stage = Path.Combine(Path.GetDirectoryName(destination)!, $".craft-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        try
        {
            foreach ((string file, string content) in files)
                File.WriteAllText(Path.Combine(stage, file), content);

            if (!regenerate)
                Directory.Move(stage, destination);
            else
            {
                var replaced = new Stack<string>();
                try
                {
                    foreach (string file in files.Keys)
                    {
                        if (additions.Contains(file))
                            File.Move(Path.Combine(stage, file), Path.Combine(destination, file));
                        else
                            File.Replace(Path.Combine(stage, file), Path.Combine(destination, file), Path.Combine(stage, file + ".bak"));
                        replaced.Push(file);
                    }
                }
                catch
                {
                    foreach (string file in replaced)
                    {
                        if (additions.Contains(file))
                            File.Move(Path.Combine(destination, file), Path.Combine(stage, file));
                        else
                            File.Move(Path.Combine(stage, file + ".bak"), Path.Combine(destination, file), overwrite: true);
                    }
                    throw;
                }
            }
        }
        finally
        {
            if (Directory.Exists(stage))
                Directory.Delete(stage, recursive: true);
        }
    }
}
