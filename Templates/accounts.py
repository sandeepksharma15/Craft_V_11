"""Compose both starters from the installed .NET 11 Individual Accounts scaffold."""

from pathlib import Path
import re
import shutil
import subprocess

HERE = Path(__file__).parent
EXTRA_PACKAGES = ("Craft.Data", "Craft.Emails", "Craft.Identity", "Craft.IdentityEF", "Craft.Permissions")


def replace(path, before, after):
    content = path.read_text(encoding="utf-8-sig")
    if before not in content:
        raise ValueError(f"Review updated SDK scaffold in {path.name}: missing {before}")
    path.write_text(content.replace(before, after), encoding="utf-8")


def scaffold(path):
    subprocess.run(["dotnet", "new", "blazor", "--auth", "Individual", "--empty", "--interactivity",
                    "Server", "--all-interactive", "-n", "CraftDesk", "-o", str(path), "--no-restore"],
                   cwd=path.parent, check=True)
    components = path / "Components"
    account = components / "Account"
    pages = account / "Pages"
    (account / "IdentityNoOpEmailSender.cs").unlink()
    replace(components / "App.razor", '<link rel="stylesheet" href="@Assets["app.css"]" />',
            '<link rel="stylesheet" href="_content/Craft.CSS/craft.css" />\n'
            '    <link rel="stylesheet" href="@Assets["app.css"]" />\n'
            '    <link rel="stylesheet" href="@Assets["accounts.css"]" />\n    <link rel="stylesheet" href="_content/Craft.Blazor.Application/workspace.css" />')
    with (components / "_Imports.razor").open("a", encoding="utf-8") as imports:
        imports.write("\n@using Craft.Blazor.CSS\n")
    replace(account / "IdentityRevalidatingAuthenticationStateProvider.cs", "FromMinutes(30)", "FromMinutes(1)")
    replace(account / "IdentityRevalidatingAuthenticationStateProvider.cs", "every 30 minutes", "every minute")
    replace(account / "Shared/ManageNavMenu.razor", "</ul>",
            '    <li><NavLink href="Account/Manage/Sessions">Sessions</NavLink></li>\n</ul>')
    replace(pages / "Login.razor", "lockoutOnFailure: false", "lockoutOnFailure: true")
    replace(pages / "Register.razor", "identityErrors = result.Errors;", '''if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                RedirectManager.RedirectTo("Account/RegisterConfirmation");
                return;
            }
            identityErrors = result.Errors;''')
    replace(pages / "Register.razor", '''RedirectManager.RedirectTo(
                "Account/RegisterConfirmation",
                new() { ["email"] = Input.Email, ["returnUrl"] = ReturnUrl });''',
            'RedirectManager.RedirectTo("Account/RegisterConfirmation");')
    # The SDK uses plain forms and fetch for some posts. Supply the same CSRF
    # token that EditForm sends automatically when UseAntiforgery is enabled.
    script = account / "Shared/PasskeySubmit.razor.js"
    replace(script, "credentials: 'include',", """credentials: 'same-origin',
        headers: { RequestVerificationToken: document.querySelector('input[name="__RequestVerificationToken"]').value },""")
    replace(script, "username=${email}", "username=${encodeURIComponent(email)}")
    for file in account.rglob("*.razor"):
        content = file.read_text(encoding="utf-8-sig")
        content = re.sub(r'^( *)(<form .*method="post">)$', r'\1\2\n\1    <AntiforgeryToken />',
                         content, flags=re.M)
        content = re.sub(r' +// .*lockout.*\n', '', content)
        content = re.sub(r'    <div class="col-lg-4 col-lg-offset-2">.*?<ExternalLoginPicker />\s*</section>\s*</div>',
                         '', content, flags=re.S)
        content = content.replace('class="form-control', 'class="craft-input form-control')
        content = re.sub('class="(w-100 )?btn ', 'class="craft-button btn ', content)
        if file.stem in ("Register", "SetPassword", "ChangePassword", "ResetPassword"):
            content = content.replace("MinimumLength = 6)", "MinimumLength = 12)")
        content = content.replace("Scan the QR Code or enter this key", "Enter this key")
        content = content.replace("scanned the QR code or input", "entered")
        content = re.sub(' +<div .*enable QR code generation.*\n', '', content)
        file.write_text(content, encoding="utf-8")
    db = path / "Data/ApplicationDbContext.cs"
    replace(db, "using Microsoft.AspNetCore.Identity.EntityFrameworkCore;", "using Microsoft.AspNetCore.Identity;")
    replace(db, "IdentityDbContext<ApplicationUser>", "Craft.IdentityEF.CraftIdentityDbContext<ApplicationUser, IdentityRole, string>")


def stage_accounts(folder, source, feed, version, packages, aspire):
    ui = folder / "UI" if aspire else folder
    for name in ("Components", "Data", "wwwroot"):
        shutil.copytree(source / name, ui / name, ignore=shutil.ignore_patterns("*.db*"))
    replace(ui / "Components/App.razor", "CraftDesk.styles.css",
            "UI.styles.css" if aspire else "CraftStarter.styles.css")
    tokens = {"VERSION": version, "CATALOG": "", "PROJECTS": "", "HOSTING": "services.AddHealthChecks();"}
    if aspire:
        tokens.update(CATALOG="                    <Catalog />",
                      PROJECTS='    <PackageReference Include="Microsoft.IdentityModel.JsonWebTokens" Version="8.23.0" />\n'
                               '    <ProjectReference Include="../Domain/Domain.csproj" />\n'
                               '    <ProjectReference Include="../ServiceDefaults/ServiceDefaults.csproj" />\n',
                      HOSTING='''builder.AddServiceDefaults();
CatalogClient.Register(builder);''')
    for root, destination in [(HERE / "Accounts", ui), (HERE / "Aspire", folder)]:
        if not aspire and root.name == "Aspire":
            continue
        for file in root.rglob("*"):
            if not file.is_file() or {"bin", "obj", ".vs"}.intersection(file.parts):
                continue
            target = destination / str(file.relative_to(root)).removesuffix(".in")
            target.parent.mkdir(parents=True, exist_ok=True)
            content = re.sub(r"@@([A-Z]+)@@", lambda match: tokens[match[1]], file.read_text(encoding="utf-8"))
            target.write_text(content, encoding="utf-8")
    if aspire:
        (ui / "CraftStarter.csproj").rename(ui / "UI.csproj")
    (ui / "CraftPackages").mkdir()
    for package in packages + EXTRA_PACKAGES:
        shutil.copy(feed / f"{package}.{version}.nupkg", ui / "CraftPackages")
    shutil.copy(HERE.parent / "LICENSE.txt", folder)
    (folder / ".gitignore").write_text("bin/\nobj/\nApp_Data/\n.vs/\n*.user\n", encoding="utf-8")
