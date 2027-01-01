namespace Craft.Cli;

internal static class Enterprise
{
    internal static void Write(string root, string name, bool preview)
    {
        if (!File.Exists(Path.Combine(root, "Api", "RecordApi.cs")) ||
            !File.Exists(Path.Combine(root, "UI", "RecordClient.cs")))
            throw new ArgumentException("Incomplete Enterprise starter.");

        string source = Generator.Template("Entity").Replace("__Entity__", name);
        var generator = new Generator(Schema.Parse(name, source), true);
        Dictionary<string, string> files = generator.Generate(enterprise: true);
        foreach (string relative in files.Keys)
        {
            string project = relative.Split('/')[0];
            string path = Path.Combine(root, project);
            if (!File.Exists(Path.Combine(path, project + ".csproj")))
                throw new ArgumentException($"Missing Enterprise project {project}.");

            string modules = Path.Combine(path, "Modules");
            if (new DirectoryInfo(path).LinkTarget is not null || new DirectoryInfo(modules).LinkTarget is not null)
                throw new ArgumentException($"Linked directory in {project}.");

            if (Directory.Exists(modules) && Directory.EnumerateFileSystemEntries(modules)
                .Any(item => string.Equals(Path.GetFileName(item), name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Existing module {name} in {project}.");

            Console.WriteLine(Path.Combine(root, relative));
        }

        if (preview)
            return;

        List<string> written = [];
        try
        {
            foreach ((string relative, string content) in files)
            {
                string file = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
                written.Add(file);
                using var writer = new StreamWriter(stream);
                writer.Write(content);
            }
        }
        catch
        {
            foreach (string file in written)
                File.Delete(file);
            throw;
        }
    }
}
