using System.Text.RegularExpressions;

namespace Craft.Cli;

internal sealed class Generator(Schema schema, bool accounts)
{
    internal static string? Overrides { get; set; }

    internal static string Render(string file, Dictionary<string, string> tokens)
        => Regex.Replace(Template(file), "__([A-Za-z]+)__", match =>
            tokens.TryGetValue(match.Groups[1].Value, out string? value)
                ? value : throw new ArgumentException($"Unknown template token {match.Value}."));

    internal static string Template(string name)
    {
        if (Overrides is not null && File.Exists(Path.Combine(Overrides, name + ".tpl")))
            return File.ReadAllText(Path.Combine(Overrides, name + ".tpl")).ReplaceLineEndings("\n");

        using var reader = new StreamReader(typeof(Generator).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing template {name}."));
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    internal static Dictionary<string, string> Common(string name, bool accounts) => new()
    {
        ["Entity"] = name,
        ["Key"] = name.ToLowerInvariant(),
        ["Auth"] = accounts ? "    [CascadingParameter] private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState> Authentication { get; set; } = default!;\n" : "",
        ["Principal"] = accounts
                ? "async Task<ClaimsPrincipal> UserAsync() => (await Authentication).User;"
                : "static Task<ClaimsPrincipal> UserAsync() => Task.FromResult(new ClaimsPrincipal());",
        ["Map"] = accounts ? $"\n\n    public override void Map(WebApplication app) => {name}Api.Map(app);" : ""
    };

    internal Dictionary<string, string> Tokens()
    {
        string name = schema.Name;
        Field[] fields = schema.Fields;
        Field[] strings = fields.Where(field => field.Text).ToArray();
        string label = strings[0].Name;
        string Join(Func<Field, string> format, string separator = ", ") => string.Join(separator, fields.Select(format));
        var values = new Dictionary<string, string>
        {
            ["Namespace"] = schema.Namespace,
            ["Keywords"] = string.Join(" ", strings.Select(field => field.Name)),
            ["Label"] = label,
            ["Parameters"] = Join(field => $"{field.Type} {field.Name}"),
            ["Fields"] = Join(field => $"    [{field.Validation}]\n    public {field.Type} {field.Name} {{ get; set; }}" +
                (field.Text ? " = \"\";" : ""), "\n\n"),
            ["Copy"] = Join(field => $"        {field.Name} = this.{field.Name}", ",\n"),
            ["Values"] = Join(field => $"row.{field.Name}"),
            ["Search"] = string.Join(" || ", strings.Select(field => $"row.{field.Name}.ToLower().Contains(term)")),
            ["Filters"] = string.Join("\n", strings.Select(field =>
                $"                \"{field.Name}\" => source.Where(row => row.{field.Name}.ToLower().Contains(filter)),")),
            ["Sort"] = string.Join("\n", fields.Where(field => field.Type != "decimal").Select(field =>
                $"                case \"{field.Name}\":\n                    query.Sort(row => row.{field.Name}, sort.Descending);\n                    break;")),
            ["Columns"] = Join(field =>
                $"        <CraftGridColumn PropertyExpression=\"row => row.{field.Name}\" Title='@Localizer[\"{field.Name}\"]' Culture=\"Localizer.Culture\"" +
                (field.Type != "decimal" ? " Sortable" : "") + (field.Text ? " Searchable Filterable" : "") +
                (field.Name == label ? " Hideable=\"false\" CardFieldType=\"CardFieldType.Title\"" : "") + " />", "\n"),
            ["Details"] = Join(field => $"            <dt>@Localizer[\"{field.Name}\"]</dt><dd>@Localizer.Display(row.{field.Name})</dd>", "\n"),
            ["Select"] = Join(field => $"[F_{field.Name}] AS [{field.Name}]"),
            ["Names"] = Join(field => $"[F_{field.Name}]"),
            ["Insert"] = Join(field => $"{{row.{field.Name}}}"),
            ["Update"] = Join(field => $"[F_{field.Name}] = {{row.{field.Name}}}"),
            ["SqlColumns"] = Join(field => $"                [F_{field.Name}] {field.SqlType} NOT NULL", ",\n"),
        };

        foreach ((string key, string value) in Common(name, accounts))
            values[key] = value;

        return values;
    }

    internal Dictionary<string, string> Generate(bool enterprise = false)
    {
        string name = schema.Name;
        Dictionary<string, string> values = Tokens();
        string Render(string file) => Generator.Render(file, values);
        values["Reset"] = enterprise ? "        _uncertain = false;\n" : "";
        values["Commit"] = Render(enterprise ? "EnterpriseCommit" : "Commit").TrimEnd();
        if (enterprise)
        {
            values["Map"] = "";
            string Client(string template) => Render(template).Replace(name + "Service", name + "Client");
            return new()
            {
                [$"Domain/Modules/{name}/{name}Definition.cs"] = Render("EnterpriseDomain"),
                [$"Contracts/Modules/{name}/{name}Contracts.cs"] = Render("EnterpriseContracts"),
                [$"Application/Modules/{name}/{name}Service.cs"] = Render("EnterpriseApplication"),
                [$"Infrastructure/Modules/{name}/{name}Repository.cs"] = Render("EnterpriseInfrastructure"),
                [$"Api/Modules/{name}/{name}Endpoints.cs"] = Render("EnterpriseApi"),
                [$"UI/Modules/{name}/{name}Client.cs"] = Render("EnterpriseClient"),
                [$"UI/Modules/{name}/{name}Module.cs"] = Client("Module"),
                [$"UI/Modules/{name}/{name}Page.razor"] = Client("Page")
            };
        }

        var files = new Dictionary<string, string>
        {
            [name + "Contracts.cs"] = Render("Contracts"),
            [name + "Service.cs"] = Render(accounts ? "Store" : "Preview"),
            [name + "Module.cs"] = Render("Module"),
            [name + "Page.razor"] = Render("Page")
        };
        if (accounts)
        {
            files.Add(name + "Api.cs", Render("Api"));
            files.Add("Create" + name + ".cs", Render("Migration"));
        }

        return files;
    }
}
