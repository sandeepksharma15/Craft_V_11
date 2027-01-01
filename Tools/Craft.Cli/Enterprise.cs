namespace Craft.Cli;

internal static class Enterprise
{
    internal static void Write(string root, string name, bool preview, bool regenerate, string? entity, string? detail)
    {
        if (!File.Exists(Path.Combine(root, "Api", "RecordApi.cs")) ||
            !File.Exists(Path.Combine(root, "UI", "RecordClient.cs")))
            throw new ArgumentException("Incomplete Enterprise starter.");

        if (!File.Exists(Path.Combine(root, "UI", "WriteResult.cs"))
            || !File.Exists(Path.Combine(root, "Infrastructure", "CreateOperationReceipts.cs")))
            throw new ArgumentException("Upgrade the Enterprise starter first or use the CLI from its original kit.");

        Dictionary<string, string> files;
        string layout = "standard";
        if (entity is null)
        {
            string source = Generator.Template("Entity").Replace("__Entity__", name);
            files = new Generator(Schema.Parse(name, source), true).Generate(enterprise: true);
        }
        else
        {
            if (!File.Exists(Path.Combine(root, "Application", "EntityRepository.cs")))
                throw new ArgumentException("Use an Enterprise starter with typed module support.");

            Schema master = ReadEntity(root, name, entity);
            Schema? child = detail is null ? null : ReadEntity(root, Path.GetFileNameWithoutExtension(detail), detail);
            if (string.Equals(name, child?.Name, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Use a distinct detail class.");

            layout = Layout(master) + (child is null ? "" : "|" + Layout(child));
            CheckMappings(root, master, child);
            files = new TypedModule(master, child).Generate();
        }

        foreach (string relative in files.Keys)
        {
            string project = relative.Split('/')[0];
            string path = Path.Combine(root, project);
            if (!File.Exists(Path.Combine(path, project + ".csproj")))
                throw new ArgumentException($"Missing Enterprise project {project}.");

            string modules = Path.Combine(path, "Modules");
            if (new DirectoryInfo(path).LinkTarget is not null || new DirectoryInfo(modules).LinkTarget is not null
                || new DirectoryInfo(Path.Combine(modules, name)).LinkTarget is not null)
                throw new ArgumentException($"Linked directory in {project}.");

            if (!regenerate && Directory.Exists(modules) && Directory.EnumerateFileSystemEntries(modules)
                .Any(item => string.Equals(Path.GetFileName(item), name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Existing module {name} in {project}.");

            Console.WriteLine(Path.Combine(root, relative));
        }

        string manifest = $"UI/Modules/{name}/.craft-files";
        string header = $"enterprise-v1 {layout}\n";
        if (regenerate)
        {
            Dictionary<string, string> current = files.Keys.ToDictionary(file => file, file => Output.Read(root, file));
            if (Output.Read(root, manifest) != header + Output.Inventory(current))
                throw new ArgumentException("Modified generated files or incompatible layout. Review changes manually.");

            string migration = $"Infrastructure/Modules/{name}/Create{name}.cs";
            if (current.TryGetValue(migration, out string? sql) && sql != files[migration])
                throw new ArgumentException("Preserve the existing migration and create a separate migration.");
        }

        if (preview)
            return;

        files.Add(manifest, header + Output.Inventory(files));
        Commit(root, files, regenerate);
    }

    private static void CheckMappings(string root, Schema master, Schema? child)
    {
        string modules = Path.Combine(root, "UI", "Modules");
        string[] types = child is null ? [master.Namespace + "." + master.Name]
            : [master.Namespace + "." + master.Name, child.Namespace + "." + child.Name];

        foreach (string directory in Directory.EnumerateDirectories(modules))
        {
            if (Path.GetFileName(directory) == master.Name || new DirectoryInfo(directory).LinkTarget is not null
                || !File.Exists(Path.Combine(directory, ".craft-files")))
                continue;

            string header = Output.Read(directory, ".craft-files").Split('\n')[0];
            if (!header.StartsWith("enterprise-v1 ", StringComparison.Ordinal))
                continue;

            foreach (string mapping in header["enterprise-v1 ".Length..].Split('|'))
            {
                string type = mapping.Split(':')[0];
                if (types.Contains(type))
                    throw new ArgumentException($"{type} is already mapped in {Path.GetFileName(directory)}.");
            }
        }
    }

    private static string Layout(Schema schema)
        => $"{schema.Namespace}.{schema.Name}:" + string.Join(",", schema.Fields.Select(field => $"{field.Name}:{field.Type}"));

    private static Schema ReadEntity(string root, string name, string file)
    {
        Schema.CheckName(name);
        string domain = Path.Combine(root, "Domain");
        string relative = Path.GetRelativePath(domain, file);
        if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal)
            || Path.GetFileName(file) != name + ".cs" || new DirectoryInfo(domain).LinkTarget is not null)
            throw new ArgumentException($"Use Domain/{name}.cs or a subdirectory.");

        for (DirectoryInfo? folder = new FileInfo(file).Directory; folder is not null && folder.FullName != domain; folder = folder.Parent)
        {
            if (folder.LinkTarget is not null)
                throw new ArgumentException("Linked entity directory.");
        }

        return Schema.Parse(name, Output.Read(domain, relative), persistence: true);
    }

    private static void Commit(string root, Dictionary<string, string> files, bool regenerate)
    {
        string stage = Path.Combine(root, $".craft-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        var written = new Stack<(string File, string Backup)>();
        try
        {
            foreach ((string relative, string content) in files)
            {
                string file = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                string temporary = Path.Combine(stage, written.Count.ToString());
                string backup = temporary + ".bak";
                File.WriteAllText(temporary, content);
                if (regenerate)
                    File.Replace(temporary, file, backup);
                else
                    File.Move(temporary, file);

                written.Push((file, backup));
            }
        }
        catch
        {
            while (written.TryPeek(out var entry))
            {
                if (regenerate)
                    File.Move(entry.Backup, entry.File, overwrite: true);
                else
                    File.Delete(entry.File);

                written.Pop();
            }

            throw;
        }
        finally
        {
            if (written.Count == 0 || written.Count == files.Count)
                Directory.Delete(stage, recursive: true);
        }
    }
}
