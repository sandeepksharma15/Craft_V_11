"""Keep independent foundation and client packages free of server/provider dependencies."""
from pathlib import Path
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
source = root / "Source"
foundation = {p.stem: p for p in (source / "Core").glob("*/*.csproj")}
foundation["Craft.HttpServices"] = source / "Web/Craft.HttpServices/Craft.HttpServices.csproj"

for name, project in foundation.items():
    refs = set()
    tree = ET.parse(project)
    for reference in tree.findall(".//ProjectReference"):
        path = (project.parent / reference.attrib["Include"].replace("\\", "/")).resolve()
        if path not in foundation.values() or path.stem == "Craft.HttpServices":
            raise SystemExit(f"{name}: non-foundation reference {path}")
        refs.add(path.stem)

    for reference in tree.findall(".//PackageReference"):
        package = reference.get("Include", "")
        if package.startswith(("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                               "Microsoft.Extensions.Identity", "DocumentFormat.OpenXml", "PdfPig", "Markdig")):
            raise SystemExit(f"{name}: inappropriate dependency {package}")
    if tree.findall(".//FrameworkReference"):
        raise SystemExit(f"{name}: unexpected framework dependency")
    if name == "Craft.Core" and (refs or tree.findall(".//PackageReference")):
        raise SystemExit("Craft.Core must remain independent of all application packages")
    print(f"{name}: boundary verified")

aspnet = source / "Web/Craft.AspNetCore/Craft.AspNetCore.csproj"
tree = ET.parse(aspnet)
refs = {(aspnet.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Core", "Craft.Domain"} or tree.findall(".//PackageReference"):
    raise SystemExit("Craft.AspNetCore must depend only on Core, Domain and the shared ASP.NET framework")
frameworks = {ref.attrib["Include"] for ref in tree.findall(".//FrameworkReference")}
if frameworks != {"Microsoft.AspNetCore.App"}:
    raise SystemExit("Unexpected Craft.AspNetCore framework references")
print("Craft.AspNetCore: boundary verified")

data = source / "Data/Craft.Data/Craft.Data.csproj"
tree = ET.parse(data)
refs = {(data.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Domain"} or tree.findall(".//FrameworkReference"):
    raise SystemExit("Craft.Data must remain independent of tenancy, Identity and ASP.NET")
print("Craft.Data: boundary verified")

tenancy = source / "Security/Craft.MultiTenant/Craft.MultiTenant.csproj"
tree = ET.parse(tenancy)
refs = {(tenancy.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Core", "Craft.Data", "Craft.AspNetCore"} or tree.findall(".//PackageReference"):
    raise SystemExit("Craft.MultiTenant must not require a specific database, Identity or auditing package")
print("Craft.MultiTenant: boundary verified")

identity = source / "Data/Craft.IdentityEF/Craft.IdentityEF.csproj"
tree = ET.parse(identity)
refs = {(identity.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Data", "Craft.Identity"}:
    raise SystemExit("Base IdentityEF must remain independent of JWT and tenancy")
print("Craft.IdentityEF: boundary verified")

security = source / "Data/Craft.IdentityEF.Security/Craft.IdentityEF.Security.csproj"
tree = ET.parse(security)
refs = {(security.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.IdentityEF", "Craft.Authentication", "Craft.MultiTenant"} or tree.findall(".//PackageReference"):
    raise SystemExit("Durable identity integration must remain provider neutral")
print("Craft.IdentityEF.Security: boundary verified")

configuration = source / "Infrastructure/Craft.Configuration/Craft.Configuration.csproj"
tree = ET.parse(configuration)
packages = {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")}
if (packages != {"Microsoft.Extensions.Options.ConfigurationExtensions", "Microsoft.Extensions.Options.DataAnnotations"}
        or tree.findall(".//ProjectReference") or tree.findall(".//FrameworkReference")):
    raise SystemExit("Craft.Configuration must remain host, cloud, persistence and Craft package independent")
print("Craft.Configuration: boundary verified")

cache = source / "Infrastructure/Craft.Cache/Craft.Cache.csproj"
tree = ET.parse(cache)
refs = {(cache.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
packages = {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")}
if (refs != {"Craft.Core"} or packages != {"Microsoft.Extensions.Caching.Memory"}
        or tree.findall(".//FrameworkReference")):
    raise SystemExit("Craft.Cache must stay independent of EF, ASP.NET, Redis and other Craft integrations")
print("Craft.Cache: boundary verified")

files = source / "Infrastructure/Craft.Files/Craft.Files.csproj"
tree = ET.parse(files)
refs = {(files.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Core"} or tree.findall(".//PackageReference") or tree.findall(".//FrameworkReference"):
    raise SystemExit("Craft.Files must remain independent of ASP.NET, EF, Blazor and cloud libraries")
print("Craft.Files: boundary verified")

logging = source / "Infrastructure/Craft.Logging/Craft.Logging.csproj"
tree = ET.parse(logging)
packages = {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")}
if (packages != {"Serilog.Extensions.Hosting", "Serilog.Settings.Configuration"}
        or tree.findall(".//ProjectReference") or tree.findall(".//FrameworkReference")):
    raise SystemExit("Craft.Logging must remain independent of persistence, auditing and ASP.NET")
for project in source.rglob("*.csproj"):
    if project != logging:
        for reference in ET.parse(project).findall(".//ProjectReference"):
            if (project.parent / reference.attrib["Include"].replace("\\", "/")).resolve() == logging:
                raise SystemExit(f"{project.stem}: optional Serilog integration must remain host-owned")
print("Craft.Logging: boundary verified")

outbox = source / "Data/Craft.Outbox/Craft.Outbox.csproj"
tree = ET.parse(outbox)
refs = {(outbox.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Data", "Craft.Core"} or tree.findall(".//PackageReference") or tree.findall(".//FrameworkReference"):
    raise SystemExit("Craft.Outbox must remain independent of web, providers, auditing, brokers and jobs")
jobs = source / "Infrastructure/Craft.Jobs/Craft.Jobs.csproj"
for project in source.rglob("*.csproj"):
    if project not in {outbox, jobs} and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() == outbox
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: outbox must remain opt-in")
print("Craft.Outbox: boundary verified")

tree = ET.parse(jobs)
refs = {(jobs.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Outbox", "Craft.MultiTenant"} or tree.findall(".//PackageReference") or tree.findall(".//FrameworkReference"):
    raise SystemExit("Craft.Jobs must remain optional and provider/broker independent")
email_bridge = source / "Infrastructure/Craft.Emails.Jobs/Craft.Emails.Jobs.csproj"
reporting_jobs = source / "Infrastructure/Craft.Reporting.Jobs/Craft.Reporting.Jobs.csproj"
workflow_jobs = source / "Infrastructure/Craft.Workflow.Jobs/Craft.Workflow.Jobs.csproj"
search_jobs = source / "Infrastructure/Craft.Search.Jobs/Craft.Search.Jobs.csproj"
notification_jobs = source / "Infrastructure/Craft.Notifications.Jobs/Craft.Notifications.Jobs.csproj"
notification_emails = source / "Infrastructure/Craft.Notifications.Emails/Craft.Notifications.Emails.csproj"
notifications = source / "Infrastructure/Craft.Notifications/Craft.Notifications.csproj"
for project in source.rglob("*.csproj"):
    if project not in {jobs, email_bridge, notification_jobs, reporting_jobs, workflow_jobs, search_jobs} and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() == jobs
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: jobs must remain opt-in")
print("Craft.Jobs: boundary verified")

emails = source / "Infrastructure/Craft.Emails/Craft.Emails.csproj"
tree = ET.parse(emails)
refs = {(emails.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
packages = {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")}
if (refs != {"Craft.Core"} or packages != {"MailKit", "System.Security.Cryptography.Pkcs"}
        or tree.findall(".//FrameworkReference")):
    raise SystemExit("Craft.Emails must remain independent of persistence, jobs and web")
print("Craft.Emails: boundary verified")

tree = ET.parse(email_bridge)
refs = {(email_bridge.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Emails", "Craft.Jobs"} or tree.findall(".//PackageReference") or tree.findall(".//FrameworkReference"):
    raise SystemExit("Durable email must compose only email and jobs")
for project in source.rglob("*.csproj"):
    if project not in {emails, email_bridge, notification_emails, reporting_jobs} and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() in {emails, email_bridge}
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: email must remain opt-in")
print("Craft.Emails.Jobs: boundary verified")

for project, expected in (
    (notifications, {"Craft.Core"}),
    (notification_jobs, {"Craft.Notifications", "Craft.Jobs"}),
    (notification_emails, {"Craft.Notifications", "Craft.Emails"}),
):
    tree = ET.parse(project)
    refs = {(project.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
    if refs != expected or tree.findall(".//PackageReference") or tree.findall(".//FrameworkReference"):
        raise SystemExit(f"{project.stem}: unexpected notification dependency")
    print(f"{project.stem}: boundary verified")
for project in source.rglob("*.csproj"):
    if project not in {notifications, notification_jobs, notification_emails, workflow_jobs} and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() in {notifications, notification_jobs, notification_emails}
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: notifications must remain opt-in")

permissions = source / "Security/Craft.Permissions/Craft.Permissions.csproj"
permission_ef = source / "Data/Craft.Permissions.IdentityEF/Craft.Permissions.IdentityEF.csproj"
permission_web = source / "Web/Craft.Permissions.AspNetCore/Craft.Permissions.AspNetCore.csproj"
permission_generator = source / "Security/Craft.Permissions.Generators/Craft.Permissions.Generators.csproj"
permission_blazor = source / "UI/Craft.Permissions.Blazor/Craft.Permissions.Blazor.csproj"
for project, expected, packages, frameworks in (
    (permissions, {"Craft.Core"}, set(), set()),
    (permission_ef, {"Craft.Permissions", "Craft.IdentityEF.Security"}, set(), set()),
    (permission_web, {"Craft.Permissions", "Craft.AspNetCore"}, set(), {"Microsoft.AspNetCore.App"}),
    (permission_generator, set(), {"Microsoft.CodeAnalysis.CSharp"}, set()),
    (permission_blazor, {"Craft.Permissions"}, {"Microsoft.AspNetCore.Components.Web"}, set()),
):
    tree = ET.parse(project)
    refs = {(project.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
    if (refs != expected or {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")} != packages
            or {ref.attrib["Include"] for ref in tree.findall(".//FrameworkReference")} != frameworks):
        raise SystemExit(f"{project.stem}: unexpected permission dependency")
    print(f"{project.stem}: boundary verified")
for project in source.rglob("*.csproj"):
    if project not in {permissions, permission_ef, permission_web, permission_generator, permission_blazor} and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() in {permissions, permission_ef, permission_web, permission_generator, permission_blazor}
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: permissions must remain opt-in")

for project in source.rglob("*.csproj"):
    if project != permission_blazor and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() == permission_blazor
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: Blazor integration must remain opt-in")

blazor = source / "UI/Craft.Blazor/Craft.Blazor.csproj"
tree = ET.parse(blazor)
if (tree.findall(".//ProjectReference") or tree.findall(".//FrameworkReference")
        or {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")} != {"Microsoft.AspNetCore.Components.Web"}):
    raise SystemExit("Craft.Blazor must remain independent of host, persistence and permissions")
for project in source.rglob("*.csproj"):
    if project != blazor and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() == blazor
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: browser integration must remain opt-in")
print("Craft.Blazor: boundary verified")

primitives = source / "UI/Craft.Blazor.Primitives/Craft.Blazor.Primitives.csproj"
tree = ET.parse(primitives)
if (tree.findall(".//ProjectReference") or tree.findall(".//FrameworkReference")
        or {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")} != {"Microsoft.AspNetCore.Components.Web"}):
    raise SystemExit("Craft.Blazor.Primitives must remain independent of hosting, transport, permissions and UI providers")
print("Craft.Blazor.Primitives: boundary verified")

components = source / "UI/Craft.Blazor.Components/Craft.Blazor.Components.csproj"
adapter = source / "UI/Craft.Blazor.MudBlazor/Craft.Blazor.MudBlazor.csproj"
for project, expected_refs, expected_packages in (
    (source / "UI/Craft.CSS/Craft.CSS.csproj", set(), set()),
    (source / "UI/Craft.Blazor.CSS/Craft.Blazor.CSS.csproj",
     {"Craft.CSS", "Craft.Blazor.Components", "Craft.Utilities"}, {"Microsoft.AspNetCore.Components.Web"}),
    (source / "UI/Craft.Blazor.CSS.Export/Craft.Blazor.CSS.Export.csproj",
     {"Craft.Blazor.CSS", "Craft.Reporting"}, set()),
    (source / "Infrastructure/Craft.Reporting/Craft.Reporting.csproj",
     set(), {"DocumentFormat.OpenXml", "PdfPig"}),
    (reporting_jobs, {"Craft.Reporting", "Craft.Emails", "Craft.Jobs"}, set()),
    (workflow_jobs, {"Craft.Workflow", "Craft.Notifications.Jobs", "Craft.Jobs"}, set()),
    (search_jobs, {"Craft.Search", "Craft.Jobs", "Craft.Search.Advanced"}, set()),
    (source / "Infrastructure/Craft.AI/Craft.AI.csproj", set(), {"Microsoft.Extensions.AI.Abstractions"}),
    (source / "Infrastructure/Craft.AI.OpenAI/Craft.AI.OpenAI.csproj", {"Craft.AI"}, {"Microsoft.Extensions.AI.OpenAI"}),
    (source / "Infrastructure/Craft.AI.Search/Craft.AI.Search.csproj", {"Craft.AI", "Craft.Search.Advanced"}, set()),
    (source / "Infrastructure/Craft.AI.Documents/Craft.AI.Documents.csproj", {"Craft.AI", "Craft.Documents.Storage"}, set()),
    (source / "UI/Craft.Blazor.AI/Craft.Blazor.AI.csproj", {"Craft.AI", "Craft.Blazor.CSS"}, {"Microsoft.AspNetCore.Components.Web"}),
    (source / "Infrastructure/Craft.Search/Craft.Search.csproj", set(), set()),
    (source / "Infrastructure/Craft.Search.Advanced/Craft.Search.Advanced.csproj", {"Craft.Search"}, set()),
    (source / "Infrastructure/Craft.Search.Documents/Craft.Search.Documents.csproj", {"Craft.Search", "Craft.Documents.Storage"}, set()),
    (source / "Infrastructure/Craft.Search.PostgreSQL/Craft.Search.PostgreSQL.csproj", {"Craft.Search", "Craft.Search.Advanced"}, {"Npgsql"}),
    (source / "UI/Craft.Blazor.Search/Craft.Blazor.Search.csproj", {"Craft.Search", "Craft.Search.Advanced", "Craft.Blazor.CSS"}, {"Microsoft.AspNetCore.Components.Web"}),
    (source / "Infrastructure/Craft.Documents.Management/Craft.Documents.Management.csproj", {"Craft.Workflow"}, set()),
    (source / "Infrastructure/Craft.Documents.Storage/Craft.Documents.Storage.csproj",
     {"Craft.Documents.Management", "Craft.Files"}, {"Microsoft.EntityFrameworkCore"}),
    (source / "Infrastructure/Craft.Workflow/Craft.Workflow.csproj", set(), set()),
    (source / "UI/Craft.Blazor.CSS.Http/Craft.Blazor.CSS.Http.csproj",
     {"Craft.Blazor.CSS", "Craft.HttpServices"}, {"Microsoft.AspNetCore.Components.Web"}),
    (components, {"Craft.Core"}, {"Microsoft.AspNetCore.Components.Web"}),
    (adapter, {"Craft.Blazor.Components", "Craft.HttpServices"},
     {"Microsoft.AspNetCore.Components.Web", "Microsoft.Extensions.Localization", "MudBlazor"}),
):
    tree = ET.parse(project)
    refs = {(project.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
    packages = {ref.attrib["Include"] for ref in tree.findall(".//PackageReference")}
    if refs != expected_refs or packages != expected_packages or tree.findall(".//FrameworkReference"):
        raise SystemExit(f"{project.stem}: optional UI boundary violated")
for project in source.rglob("*.csproj"):
    if project != adapter and any(
        (project.parent / ref.attrib["Include"].replace("\\", "/")).resolve() == adapter
        for ref in ET.parse(project).findall(".//ProjectReference")
    ):
        raise SystemExit(f"{project.stem}: MudBlazor adapter must remain opt-in")
print("Craft.Blazor.Components and Craft.Blazor.MudBlazor: boundaries verified")

interactive = root / "Samples/Craft.Catalog.Interactive/Craft.Catalog.Interactive.csproj"
tree = ET.parse(interactive)
refs = {(interactive.parent / ref.attrib["Include"]).resolve().stem for ref in tree.findall(".//ProjectReference")}
if refs != {"Craft.Blazor", "Craft.Blazor.Primitives", "Craft.Blazor.Components", "Craft.Blazor.MudBlazor", "Craft.Permissions.Blazor", "Craft.HttpServices", "Craft.Permissions.Generators"} or tree.findall(".//FrameworkReference"):
    raise SystemExit("Catalog WebAssembly client must remain independent of server projects")
print("Craft.Catalog.Interactive: boundary verified")


quickstart = root / "Samples/Craft.Quickstart/Craft.Quickstart.csproj"
direct = {(quickstart.parent / ref.attrib["Include"]).resolve() for ref in ET.parse(quickstart).findall(".//ProjectReference")}
if {project.stem for project in direct} != {"Craft.Controllers", "Craft.HttpServices", "Craft.Blazor.Primitives"}:
    raise SystemExit("Quickstart must retain its minimal direct Craft references")
pending = list(direct)
visited = set()
while pending:
    project = pending.pop()
    if project in visited:
        continue
    visited.add(project)
    pending.extend((project.parent / ref.attrib["Include"].replace("\\", "/")).resolve()
                   for ref in ET.parse(project).findall(".//ProjectReference"))
if {project.stem for project in visited} - {
    "Craft.Controllers", "Craft.HttpServices", "Craft.AspNetCore", "Craft.Blazor.Primitives",
    "Craft.Repositories", "Craft.Data", "Craft.QuerySpec", "Craft.Domain", "Craft.Core", "Craft.Extensions",
}:
    raise SystemExit("Quickstart must not acquire optional infrastructure, security or UI dependencies")
print("Craft.Quickstart: minimal role-only dependency boundary verified")
