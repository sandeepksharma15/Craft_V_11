namespace Craft.Cli;

internal sealed class TypedModule(Schema master, Schema? detail)
{
    private readonly Dictionary<string, string> _files = [];
    private readonly List<string> _registrations = [];
    private readonly List<string> _clients = [];
    private readonly List<string> _routes = [];
    private readonly List<string> _create = [];
    private readonly List<string> _drop = [];

    private string Key => master.Name.ToLowerInvariant();

    private void Add(string project, string file, string content)
        => _files.Add($"{project}/Modules/{master.Name}/{file}", content);

    internal Dictionary<string, string> Generate()
    {
        GenerateEntity(master, false);
        if (detail is not null)
            GenerateEntity(detail, true);

        Dictionary<string, string> tokens = Generator.Common(master.Name, true);
        tokens["Module"] = master.Name;
        tokens["Register"] = string.Join("\n", _registrations);
        tokens["Routes"] = string.Join("\n", _routes);
        tokens["Create"] = string.Join("\n", _create);
        tokens["Drop"] = string.Join("\n", _drop);
        tokens["Keywords"] = string.Join(" ", master.Fields.Select(field => field.Name)) + " " + detail?.Name;
        tokens["Map"] = "";
        Add("Api", master.Name + "Endpoints.cs", Generator.Render("TypedApi", tokens));
        Add("Infrastructure", "Create" + master.Name + ".cs", Generator.Render("TypedMigration", tokens));
        Add("UI", master.Name + "Module.cs", Generator.Render("Module", tokens).Replace(
            $"services.AddScoped<{master.Name}Service>()", "services" + string.Concat(_clients)));
        return _files;
    }

    private void GenerateEntity(Schema schema, bool child)
    {
        string name = schema.Name;
        string entity = $"global::{schema.Namespace}.{name}";
        var generator = new Generator(schema, true);
        Dictionary<string, string> tokens = generator.Tokens();
        tokens["Key"] = Key;
        tokens["Module"] = master.Name;
        tokens["Table"] = "Craft_" + master.Name + (child ? "_Lines" : "");
        tokens["Assign"] = string.Join("\n", schema.Fields.Select(field => $"            row.{field.Name} = draft.{field.Name};"));
        string[] sortable = schema.Fields.Where(field => field.Type != "decimal").Select(field => field.Name).ToArray();
        tokens["SortNames"] = string.Join(" or ", sortable.Select(field => $"\"{field}\""));
        tokens["Ordering"] = string.Join("\n", sortable.Select(field =>
            $"            (\"{field}\", false) => rows.OrderBy(row => row.{field}),\n" +
            $"            (\"{field}\", true) => rows.OrderByDescending(row => row.{field}),"));

        _registrations.Add($"        services.AddScoped<IEntityRepository<{entity}>, {name}Repository>();");
        _registrations.Add($"        services.AddScoped<{name}Service>();");
        _routes.Add($"        app.MapRecords<{name}Service, {name}Dto, {name}Draft>(\"{Key}\"{(child ? ", detail: true" : "")});");
        _clients.Add($".AddScoped<{name}Client>()");

        Add("Contracts", name + "Contracts.cs", Generator.Render("TypedContracts", tokens));
        Add("Application", name + "Service.cs", Generator.Render("TypedApplication", tokens));
        Add("UI", name + "Client.cs", Generator.Render("EnterpriseClient", tokens)
            .Replace($"namespace CraftModules.{name};", $"namespace CraftModules.{master.Name};"));
        tokens["Columns"] = tokens["Columns"].Replace(" Searchable Filterable", " Searchable");
        tokens["Columns"] += "\n" + $$"""
                    @if (CanWrite)
                    {
                        <CraftGridColumn Title="Actions" Field="_edit" Exportable="false" Hideable="false">
                            <Template Context="item">
                                <CraftButton Secondary OnClick="() => Edit(item)">Edit @item.{{tokens["Label"]}}</CraftButton>
                            </Template>
                        </CraftGridColumn>
                    }
            """;
        tokens["Reset"] = "        _uncertain = false;\n";
        tokens["Commit"] = Generator.Render("EnterpriseCommit", tokens).TrimEnd();
        string page = Generator.Render("Page", tokens)
            .Replace($"@namespace CraftModules.{name}", $"@namespace CraftModules.{master.Name}")
            .Replace(name + "Service Records", name + "Client Records");
        if (child)
        {
            page = page.Replace("@code {", "@code {\n    [Parameter, EditorRequired] public long ParentId { get; set; }")
                .Replace($"{Key}:{{Context.Data", $"{Key}:detail:{{ParentId}}:{{Context.Data")
                .Replace("request, token);", "request, token, ParentId);")
                .Replace("draft, _lifetime.Token)", "draft, _lifetime.Token, ParentId)");
        }
        else if (detail is not null)
        {
            page = page.Replace("        </dl>", $"        </dl>\n        <{detail.Name}Page @key=\"row.Id\" ParentId=\"row.Id\" />");
        }

        Add("UI", name + "Page.razor", page);
        GenerateStorage(schema, tokens, child);
    }

    private void GenerateStorage(Schema schema, Dictionary<string, string> tokens, bool child)
    {
        string table = tokens["Table"];
        string parentTable = "Craft_" + master.Name;
        List<string> columns = [];
        List<string> mapping = [];
        tokens["ParentFilter"] = "";
        tokens["ParentValue"] = "";
        tokens["Guard"] = "";
        tokens["Conflict"] = "";
        tokens["ForeignKey"] = "";
        if (child)
        {
            columns.Add("            ParentId = table.Column<long>(nullable: false)");
            mapping.Add("        row.Property<long>(\"ParentId\");");
            mapping.Add($"        row.HasOne<global::{master.Namespace}.{master.Name}>().WithMany()\n" +
                "            .HasForeignKey(\"Scope\", \"Account\", \"ParentId\").OnDelete(DeleteBehavior.Restrict);");
            tokens["ParentFilter"] = "\n            && EF.Property<long>(row, \"ParentId\") == owner.ParentId";
            tokens["ParentValue"] = "            entry.Property(\"ParentId\").CurrentValue = owner.ParentId;";
            tokens["Guard"] = $$"""
                        if (!await db.Set<global::{{master.Namespace}}.{{master.Name}}>().AnyAsync(parent =>
                            parent.Id == owner.ParentId && EF.Property<string>(parent, "Scope") == owner.Scope
                            && EF.Property<string>(parent, "Account") == owner.Account, token))
                            return Outcome.Missing;

                """;
            tokens["ForeignKey"] = $$"""
                            table.ForeignKey("FK_{{table}}", x => new { x.Scope, x.Account, x.ParentId },
                                "{{parentTable}}", new[] { "Scope", "Account", "Id" }, onDelete: ReferentialAction.Restrict);
                """;
        }
        else if (detail is not null)
        {
            tokens["Guard"] = $$"""
                        if (delete && await db.Set<global::{{detail.Namespace}}.{{detail.Name}}>().AnyAsync(line =>
                            EF.Property<long>(line, "ParentId") == row.Id && EF.Property<string>(line, "Scope") == owner.Scope
                            && EF.Property<string>(line, "Account") == owner.Account, token))
                            return Outcome.Conflict;

                """;
        }

        if (detail is not null)
        {
            tokens["Conflict"] = """
                        catch (DbUpdateException error) when (RecordsDb.IsForeignKeyConflict(error))
                        {
                            return Outcome.Conflict;
                        }
                """;
        }

        foreach (Field field in schema.Fields)
        {
            string type = field.Type;
            if (type is "decimal" or "DateTime")
            {
                mapping.Add($"        row.Property(x => x.{field.Name}).HasConversion<string>();");
                type = "string";
            }

            string limit = field.Length.HasValue ? $"maxLength: {field.Length}, " : "";
            columns.Add($"            {field.Name} = table.Column<{type}>({limit}nullable: false)");
        }

        tokens["Mapping"] = string.Join("\n", mapping);
        Add("Infrastructure", schema.Name + "Repository.cs", Generator.Render("TypedRepository", tokens));
        tokens["Fields"] = string.Join(",\n", columns);
        string create = Generator.Render("TypedTable", tokens);
        if (child)
            create += $"        migrationBuilder.CreateIndex(\"IX_{table}\", \"{table}\", new[] {{ \"Scope\", \"Account\", \"ParentId\" }});\n";
        _create.Add(create.TrimEnd());
        _drop.Insert(0, $"        migrationBuilder.DropTable(\"{table}\");");
    }
}
