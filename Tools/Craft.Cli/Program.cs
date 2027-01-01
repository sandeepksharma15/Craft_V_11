using Craft.Cli;

const string Usage = "craft generate module Product [--project <starter-directory>] [--entity <file.cs> [--detail <child.cs>] | --schema <file.json> | --inventory] [--templates <dir>] [--regenerate] [--dry-run]";
if (args is ["--help"] or ["-h"])
{
    Console.WriteLine(Usage);
    return 0;
}

try
{
    if (args is not ["generate", "module", string name, ..])
        throw new ArgumentException(Usage);

    Schema.CheckName(name);
    string? project = null;
    string? entity = null;
    string? detail = null;
    string? blueprint = null;
    bool regenerate = false;
    bool preview = false;
    for (int index = 3; index < args.Length; index++)
    {
        switch (args[index])
        {
            case "--project" when project is null && index + 1 < args.Length:
                project = args[++index];
                break;
            case "--entity" when entity is null && blueprint is null && index + 1 < args.Length:
                entity = Path.GetFullPath(args[++index]);
                break;
            case "--detail" when detail is null && index + 1 < args.Length:
                detail = Path.GetFullPath(args[++index]);
                break;
            case "--inventory" when entity is null && blueprint is null:
                blueprint = "";
                break;
            case "--schema" when entity is null && blueprint is null && index + 1 < args.Length:
                blueprint = File.ReadAllText(args[++index]);
                if (string.IsNullOrWhiteSpace(blueprint))
                    throw new ArgumentException("Empty schema.");
                break;
            case "--templates" when Generator.Overrides is null && index + 1 < args.Length:
                Generator.Overrides = args[++index];
                if (!Directory.Exists(Generator.Overrides))
                    throw new ArgumentException("Missing template directory.");
                break;
            case "--regenerate" when !regenerate:
                regenerate = true;
                break;
            case "--dry-run" when !preview:
                preview = true;
                break;
            default:
                throw new ArgumentException(Usage);
        }
    }

    string root = Path.GetFullPath(project ?? ".");
    if (File.Exists(Path.Combine(root, "UI", "UI.csproj")) && Directory.Exists(Path.Combine(root, "Domain")))
        root = Path.Combine(root, "UI");

    string modules = Path.Combine(root, "Modules");
    if (!File.Exists(Path.Combine(modules, "ModuleHost.cs")) || Directory.GetFiles(root, "*.csproj").Length != 1
        || new DirectoryInfo(modules).LinkTarget is not null)
        throw new ArgumentException("Choose a Craft starter directory with Modules/ModuleHost.cs.");

    string key = name.ToLowerInvariant();
    string[] reserved = ["overview", "orders", "settings", "inbox", "preferences", "administration", "workspace", "catalog", "audit", "accounts"];
    if (reserved.Contains(key) || !regenerate && Directory.EnumerateFileSystemEntries(modules)
        .Any(item => string.Equals(Path.GetFileName(item), name, StringComparison.OrdinalIgnoreCase)))
        throw new ArgumentException($"Module '{name}' already exists or is reserved.");

    bool accounts = File.Exists(Path.Combine(root, "Administration", "AccessPolicy.cs"));
    bool aspire = File.Exists(Path.Combine(root, "..", "Domain", "Domain.csproj")) && File.Exists(Path.Combine(root, "UI.csproj"));
    if (aspire && (File.Exists(Path.Combine(root, "..", "Api", "RecordApi.cs"))
        || File.Exists(Path.Combine(root, "..", "Application", "Application.csproj"))))
    {
        if (blueprint is not null || Generator.Overrides is not null || detail is not null && entity is null)
            throw new ArgumentException("Use --entity and optionally --detail for Enterprise modules.");

        Enterprise.Write(Path.GetFullPath(Path.Combine(root, "..")), name, preview, regenerate, entity, detail);
        return 0;
    }

    if (detail is not null)
        throw new ArgumentException("--detail requires the Enterprise starter.");

    if (entity is not null)
    {
        string domain = aspire ? Path.GetFullPath(Path.Combine(root, "..", "Domain")) : root;
        if (!entity.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || !new[] { root, domain }.Any(dir => entity.StartsWith(Path.TrimEndingDirectorySeparator(dir) + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
            throw new ArgumentException("Use an entity source file in the starter project or its Aspire Domain project.");
    }

    Dictionary<string, string> files;
    Collection[]? tables = null;
    if (blueprint is not null)
    {
        tables = Blueprint.Parse(blueprint == "" ? Generator.Template("Inventory") : blueprint);
        files = Blueprint.Generate(name, accounts, tables);
    }
    else
    {
        string source = entity is null ? Generator.Template("Entity").Replace("__Entity__", name) : File.ReadAllText(entity);
        Schema schema = Schema.Parse(name, source);
        files = new Generator(schema, accounts).Generate();
        if (entity is null)
            files.Add(name + ".cs", source);
    }

    string destination = Path.Combine(modules, name);
    foreach (string file in files.Keys)
        Console.WriteLine(Path.Combine(destination, file));

    Output.Write(destination, files, regenerate, preview, tables);
    if (preview)
        return 0;

    Console.WriteLine(accounts
        ? $"Build and migrate the application, then open /workspace?view={key}."
        : $"Open /shell and select {name}. Preview data is temporary.");
    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
