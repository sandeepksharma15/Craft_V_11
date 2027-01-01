"""Compose the enterprise solution with the same CLI that consumers install."""

from pathlib import Path
import shutil
import subprocess

from accounts import replace

HERE = Path(__file__).resolve().parent


def stage_enterprise(root, feed, version):
    source = HERE / "Enterprise"
    for file in source.rglob("*"):
        if file.is_file() and not {"bin", "obj", ".vs"}.intersection(file.parts):
            target = root / str(file.relative_to(source)).removesuffix(".in")
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(file, target)

    shutil.copy(feed / f"Craft.Idempotency.{version}.nupkg", root / "UI/CraftPackages")
    replace(root / "Infrastructure/Infrastructure.csproj", "@@VERSION@@", version)
    manage = root / "UI/Components/Account/Pages/Manage"
    replace(manage / "PersonalData.razor", "This page allows you to download or delete that data.",
            "This download covers your Identity profile. Contact your administrator about API business records.")
    replace(manage / "PersonalData.razor", ">Delete</a>", ">Review account closure</a>")
    closure = manage / "DeletePersonalData.razor"
    replace(closure, '<div class="alert alert-warning" role="alert">', '''@inject IConfiguration Configuration

@if (!AllowClosure)
{
    <p>Account closure requires review. Contact your administrator to arrange the disposition of your business records.</p>
}
else
{
<p>Closing your account removes local workspace data. Business records remain in the API database under your previous account ID. Registering again will not restore access.</p>
<div class="alert alert-warning" role="alert">''')
    replace(closure, "@code {", '''}

@code {
    private bool AllowClosure => Configuration["AccountClosure:Mode"] == "Retain";
''')
    replace(closure, "        if (requirePassword &&", """        if (!AllowClosure)
            return;

        if (requirePassword &&""")

    ui_guide = root / "UI/README.md"
    intro = ui_guide.read_text().split("## Generate a module")[0]
    ui_guide.write_text(intro + "See the [solution guide](../README.md) for API-owned modules.\n")
    projects = ("Contracts", "Application", "Tests")
    replace(root / "CraftStarter.slnx", "</Solution>",
            "".join(f'  <Project Path="{name}/{name}.csproj" />\n' for name in projects) + "</Solution>")
    for original in (HERE / "Aspire/Domain").glob("*.cs"):
        file = root / "Domain" / original.name
        target = root / "Contracts" / file.name
        file.rename(target)
        replace(target, "namespace Domain;", "namespace Contracts;")
    for name in ("UI/CatalogClient.cs", "UI/Components/Pages/Catalog.razor",
                 "Api/Program.cs", "Infrastructure/ServiceCatalog.cs"):
        replace(root / name, "using Domain", "using Contracts")
    for name in ("UI", "Api"):
        replace(root / name / f"{name}.csproj", "../Domain/Domain.csproj", "../Contracts/Contracts.csproj")

    program = root / "Api/Program.cs"
    replace(program, "string publicKey =", """RecordApi.Register(builder);
if (args is ["--purge-receipts"])
{
    await using WebApplication maintenance = builder.Build();
    await using AsyncServiceScope maintenanceScope = maintenance.Services.CreateAsyncScope();
    var store = maintenanceScope.ServiceProvider.GetRequiredService<Craft.Idempotency.IdempotencyStore>();
    Console.WriteLine($"Expired receipts removed: {await store.PurgeExpiredAsync()}");
    return;
}

if (args is ["--migrate"])
{
    await using WebApplication migration = builder.Build();
    await RecordApi.MigrateAsync(migration.Services);
    return;
}

string publicKey =""")
    replace(program, "app.UseExceptionHandler();", """if (app.Environment.IsDevelopment())
    await RecordApi.MigrateAsync(app.Services);

app.UseExceptionHandler();
app.UseStatusCodePages();
RecordApi.Map(app);""")
    replace(root / "AppHost/Program.cs", '/health/live', '/health/ready')
    replace(root / "AppHost/Program.cs", "var ui =", """if (builder.Configuration["Records:Provider"] is string provider)
{
    var records = builder.AddConnectionString("Records");
    api.WithEnvironment("Records__Provider", provider).WithReference(records);
}

var ui =""")
    cli = HERE.parent / "Tools/Craft.Cli/bin/Release/net11.0/Craft.Cli.dll"
    subprocess.run(["dotnet", str(cli), "generate", "module", "Asset", "--project", str(root)], check=True)
    subprocess.run(["dotnet", str(cli), "generate", "module", "PurchaseOrder",
                    "--entity", "Domain/Purchasing/PurchaseOrder.cs",
                    "--detail", "Domain/Purchasing/OrderLine.cs"], cwd=root, check=True)
