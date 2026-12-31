using System.Text.Json;
using System.Text.Json.Serialization;

namespace Craft.Cli;

internal sealed record Column(string Name, string? Target = null, bool Many = false, bool Required = true,
    bool Unique = false, int Length = 100, int? Minimum = null, int? Maximum = null);

internal sealed record Collection(string Name, Column[] Fields, string? Balance = null);

internal static class Blueprint
{
    internal static Collection[] Parse(string json)
    {
        Collection[] tables = JsonSerializer.Deserialize<Collection[]>(json, new JsonSerializerOptions
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        }) ?? [];

        if (tables.Length is < 1 or > 32 || tables.Any(table => table is null)
            || tables.DistinctBy(table => table.Name, StringComparer.OrdinalIgnoreCase).Count() != tables.Length)
            throw new ArgumentException("Supply 1–32 distinct collections.");

        foreach (Collection table in tables)
        {
            Schema.CheckName(table.Name ?? "");
            if (table.Fields is not { Length: >= 1 and <= 24 } fields || fields.Any(field => field is null)
                || fields.DistinctBy(field => field.Name, StringComparer.OrdinalIgnoreCase).Count() != fields.Length
                || fields[0] is not { Required: true, Target: null, Minimum: null, Maximum: null })
                throw new ArgumentException($"{table.Name} needs distinct fields starting with a required text label.");

            foreach (Column field in fields)
            {
                Schema.CheckName(field.Name ?? "");
                if (field.Length is < 1 or > 1024 || field.Minimum > field.Maximum
                    || field.Many && (field.Target is null || field.Unique)
                    || field.Target is not null && (field.Minimum.HasValue || field.Maximum.HasValue
                        || !tables.Any(target => target.Name == field.Target && target.Name != table.Name)))
                    throw new ArgumentException($"Invalid field {table.Name}.{field.Name}.");
            }

            if (table.Balance is not null && (!fields.Any(field => field.Name == table.Balance && field.Required
                && (field.Minimum.HasValue || field.Maximum.HasValue))
                || !fields.Any(field => field.Target is not null && field.Required && !field.Many)))
                throw new ArgumentException("Balance needs a required integer and at least one required lookup.");
        }

        CheckDependencies(tables);
        return tables;
    }

    private static void CheckDependencies(Collection[] tables)
    {
        var ready = new HashSet<string>();
        while (ready.Count < tables.Length)
        {
            int count = ready.Count;
            foreach (Collection table in tables)
            {
                if (table.Fields.All(field => !field.Required || field.Target is null || ready.Contains(field.Target)))
                    ready.Add(table.Name);
            }

            if (ready.Count == count)
            {
                string blocked = string.Join(", ", tables.Select(table => table.Name).Except(ready));
                throw new ArgumentException($"Required lookup cycle blocks {blocked}. Make a lookup in the cycle optional.");
            }
        }
    }

    internal static Dictionary<string, string> Generate(string name, bool accounts, Collection[] tables)
    {
        var tokens = Generator.Common(name, accounts);
        tokens["Examples"] = accounts ? "" : Generator.Template("Examples");
        tokens["ExampleAction"] = accounts ? "" : Generator.Template("ExampleAction");
        tokens["Keywords"] = string.Join(" ", tables.Select(table => table.Name));
        tokens["Schema"] = JsonSerializer.Serialize(JsonSerializer.Serialize(tables));
        string Render(string file) => Generator.Render(file, tokens);
        var files = new Dictionary<string, string>
        {
            [name + "Module.cs"] = Render("Module"),
            [name + "Rules.cs"] = Render("Rules"),
            [name + "Service.cs"] = Render(accounts ? "RelatedStore" : "RelatedPreview"),
            [name + "Page.razor"] = Render("RelatedPage")
        };
        if (accounts)
        {
            files.Add(name + "Api.cs", Render("RelatedApi"));
            files.Add("Upgrade" + name + "V2.cs", Render("RelatedUpgrade"));
            files.Add("Upgrade" + name + "V3.cs", Render("RelatedHistory"));
            files.Add("Create" + name + ".cs", Render("RelatedMigration"));
        }

        return files;
    }
}
