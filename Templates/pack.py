"""Build Visual Studio project ZIPs and a .NET template pack from one set of sources."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile, ZIP_DEFLATED

from enterprise import stage_enterprise
from accounts import scaffold, stage_accounts

ROOT = Path(__file__).resolve().parents[1]
SHOWCASE = ROOT / "Samples/Craft.CSS.Showcase"
PACKAGES = ("Craft.AI", "Craft.AI.Search", "Craft.Blazor.AI", "Craft.Blazor.Application", "Craft.Search", "Craft.Search.Advanced", "Craft.Blazor.Search", "Craft.Blazor.CSS", "Craft.Blazor.Components", "Craft.CSS", "Craft.Core", "Craft.Utilities",
            "Craft.Configuration", "Craft.FeatureManagement", "Craft.Reporting", "Craft.Workflow", "Craft.Documents.Management", "Craft.AspNetCore", "Craft.Domain", "Craft.Extensions")
MINIMAL_PACKAGES = ("Craft.Blazor.CSS", "Craft.Blazor.Components", "Craft.Core", "Craft.CSS", "Craft.Utilities")
LAYOUTS = {
    "Minimal": ("One interactive component and native Craft CSS", None, None, None),
    "Dashboard": ("Sidebar, team metrics and sortable requests", "#185554", "#113938", 5241),
    "Portal": ("Top navigation and searchable service cards", "#394888", "#222f58", 5242),
    "Focus": ("Single-column intake form and request history", "#653b70", "#392340", 5243),
}


def stage_shell(folder, preview):
    shutil.copytree(SHOWCASE / "Portal", folder / "Portal")
    shutil.copyfile(SHOWCASE / "wwwroot/craft-docs.css", folder / "wwwroot/craft-docs.css")
    shutil.copyfile(SHOWCASE / "wwwroot/craft-docs.js", folder / "wwwroot/craft-docs.js")
    pages = folder / "Pages" if preview else folder / "Components/Pages"
    shutil.copyfile(ROOT / "Templates/Docs.razor.in", pages / "Docs.razor")
    (folder / "Modules").mkdir()
    shutil.copyfile(SHOWCASE / "Modules/ModuleHost.cs", folder / "Modules/ModuleHost.cs")
    excluded = [] if preview else ["DemoWorkspace.cs", "ShellPreview.razor"]
    target = folder / "Shell" if preview else folder / "Components/Shell"
    shutil.copytree(SHOWCASE / "Shell", target, ignore=shutil.ignore_patterns(*excluded))


def stage(folder, kind, feed, version):
    if kind == "Minimal":
        shutil.copytree(ROOT / "Templates/Minimal", folder, ignore=shutil.ignore_patterns("bin", "obj", ".vs"))
        project = folder / "CraftStarter.csproj.in"
        project_data = project.read_text()
        project.rename(folder / "CraftStarter.csproj").write_text(project_data.replace("@@VERSION@@", version))
        shutil.copyfile(SHOWCASE / "Starters/MinimalChecklist.razor", folder / "MinimalChecklist.razor")
        shutil.copyfile(ROOT / "LICENSE.txt", folder / "LICENSE.txt")
        (folder / "CraftPackages").mkdir()
        for package in MINIMAL_PACKAGES:
            shutil.copy(feed / f"{package}.{version}.nupkg", folder / "CraftPackages")
        return

    _, primary, shell, port = LAYOUTS[kind]
    focused = kind == "Focus"
    tokens = {
        "VERSION": version, "KIND": kind, "PRIMARY": primary, "SHELL": shell, "PORT": str(port),
        "HOME": "New request" if focused else "Home",
        "VIEW": "StarterForm" if focused else "Starter" + kind,
        "NEWLINK": "" if focused else '        <NavLink href="new">New request</NavLink>\n',
    }
    source = ROOT / "Templates/App"
    for file in source.rglob("*"):
        if not file.is_file() or (focused and file.name == "New.razor"):
            continue
        if any(part in ("bin", "obj", ".vs") for part in file.parts):
            continue
        target = folder / str(file.relative_to(source)).removesuffix(".in")
        target.parent.mkdir(exist_ok=True, parents=True)
        content = re.sub(r"@@([A-Z]+)@@", lambda match: tokens[match[1]], file.read_text(encoding="utf-8"))
        target.write_text(content, encoding="utf-8")

    (folder / "UI").mkdir()
    files = ["RequestBoard.cs", "StarterFrame.razor", "StarterList.razor", "StarterForm.razor"]
    if not focused:
        files.append(f"Starter{kind}.razor")
    for name in files:
        shutil.copyfile(SHOWCASE / "Starters" / name, folder / "UI" / name)
    shutil.copyfile(SHOWCASE / "wwwroot/starter.css", folder / "wwwroot/starter.css")
    shutil.copyfile(ROOT / "LICENSE.txt", folder / "LICENSE.txt")
    (folder / "CraftPackages").mkdir()
    for package in PACKAGES:
        path = feed / f"{package}.{version}.nupkg"
        shutil.copyfile(path, folder / "CraftPackages" / path.name)


def visual_studio(folder, kind, output):
    root = ET.Element("VSTemplate", Version="3.0.0", Type="Project",
                      xmlns="http://schemas.microsoft.com/developer/vstemplate/2005")
    data = ET.SubElement(root, "TemplateData")
    for key, value in {
        "Name": f"Craft Blazor {kind}", "Description": LAYOUTS[kind][0],
        "ProjectType": "CSharp", "SortOrder": "100", "CreateNewFolder": "true",
        "DefaultName": f"Craft{kind}App", "ProvideDefaultName": "true",
        "LanguageTag": "csharp", "PlatformTag": "windows", "ProjectTypeTag": "web",
        "Icon": "Craft.ico", "PreviewImage": "Preview.png",
    }.items():
        ET.SubElement(data, key).text = value
    project = ET.SubElement(ET.SubElement(root, "TemplateContent"), "Project",
                            File="CraftStarter.csproj", ReplaceParameters="true", TargetFileName="$safeprojectname$.csproj")
    folders = {Path(): project}
    with ZipFile(output / f"Craft.Blazor.{kind}.zip", "w", ZIP_DEFLATED) as archive:
        for file in sorted(folder.rglob("*")):
            relative = file.relative_to(folder)
            parent = folders[relative.parent]
            if file.is_dir():
                folders[relative] = ET.SubElement(parent, "Folder", Name=file.name, TargetFolderName=file.name)
                continue
            replace = file.suffix != ".nupkg" and b"CraftStarter" in file.read_bytes()
            if file.suffix != ".csproj":
                ET.SubElement(parent, "ProjectItem", ReplaceParameters=str(replace).lower()).text = file.name
            content = file.read_bytes()
            if replace:
                content = content.replace(b"CraftStarter", b"$safeprojectname$")
            archive.writestr(relative.as_posix(), content)
        archive.write(ROOT / "Templates/Craft.ico", "Craft.ico")
        archive.write(ROOT / f"Templates/Previews/{kind}.png", "Preview.png")
        ET.indent(root)
        archive.writestr("Craft.vstemplate", ET.tostring(root, encoding="utf-8", xml_declaration=True))


def cli(folder, kind, description, primary="CraftStarter.csproj"):
    config = folder / ".template.config"
    config.mkdir()
    manifest = {
        "$schema": "http://json.schemastore.org/template",
        "author": "Sandeep SHARMA",
        "identity": f"Craft.Blazor.Templates.{kind}",
        "name": f"Craft Blazor {kind}",
        "description": description,
        "shortName": f"craft-{kind.lower()}",
        "classifications": ["Web", "Blazor", "Craft"],
        "tags": {"language": "C#", "type": "project"},
        "sourceName": "CraftStarter",
        "preferNameDirectory": True,
        "primaryOutputs": [{"path": primary}],
        "sources": [{"copyOnly": ["CraftPackages/**", "UI/CraftPackages/**", "LICENSE.txt"]}],
        "postActions": [{"actionId": "210D431B-A78B-4D2F-B762-4ED3E3EA9025",
                         "description": "Restore NuGet packages", "continueOnError": True,
                         "manualInstructions": [{"text": "Run dotnet restore"}]}],
    }
    (config / "template.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")


def pack_tools(version, output):
    project = ROOT / "Tools/Craft.Cli"
    tools = output / "Tools"
    tools.mkdir(exist_ok=True)
    subprocess.run(["dotnet", "pack", str(project), "-c", "Release", "-p:IsPackable=true", "-o", str(tools.resolve()),
                    f"-p:Version={version}"], check=True)
    entity = (project / "Files/Entity.tpl").read_text().replace(
        "namespace CraftModules.__Entity__;", "namespace $rootnamespace$;").replace("__Entity__", "$safeitemname$")
    with ZipFile(tools / "Craft.Entity.zip", "w", ZIP_DEFLATED) as archive:
        archive.write(ROOT / "Templates/CraftEntity.vstemplate", "CraftEntity.vstemplate")
        archive.write(ROOT / "Templates/Craft.ico", "Craft.ico")
        archive.writestr("Entity.cs", entity)


def pack(feed, version, output):
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?", version):
        raise ValueError("Use a normalized NuGet version")
    notice = (ROOT / "LICENSE.txt").read_bytes()
    if b"[year]" in notice or b"[fullname]" in notice:
        raise ValueError("Complete the license before packing")
    output.mkdir(parents=True, exist_ok=True)
    if any(output.iterdir()):
        raise ValueError("Use an empty kit directory to avoid mixing releases")
    shutil.copyfile(ROOT / "LICENSE.txt", output / "LICENSE.txt")
    pack_tools(version, output)
    shutil.copytree(ROOT / "Templates/Operations", output / "Operations", ignore=shutil.ignore_patterns("__pycache__"))
    shutil.copytree(ROOT / "Tools/Craft.Cli/Files", output / "Tools/Templates", dirs_exist_ok=True)
    shutil.copyfile(ROOT / "Tools/Craft.Cli/Files/Inventory.tpl", output / "Tools/Inventory.json")
    shutil.copyfile(ROOT / "Templates/README.md", output / "README.md")
    shutil.copytree(ROOT / "Templates/Previews", output / "Previews", dirs_exist_ok=True)
    with tempfile.TemporaryDirectory() as temp:
        work = Path(temp)
        for kind in LAYOUTS:
            folder = work / "content" / kind
            stage(folder, kind, feed, version)
            if kind != "Minimal":
                stage_shell(folder, preview=True)
            visual_studio(folder, kind, output)
            cli(folder, kind, LAYOUTS[kind][0])
        source = work / "scaffold"
        scaffold(source)
        for kind in ("Identity", "Aspire", "Enterprise"):
            folder = work / "content" / kind
            stage_accounts(folder, source, feed, version, PACKAGES, kind != "Identity")
            stage_shell(folder / "UI" if kind != "Identity" else folder, preview=False)
            if kind == "Enterprise":
                stage_enterprise(folder, feed, version)
                cli(folder, kind, "Aspire with API-owned business modules and EF Core", "CraftStarter.slnx")
            elif kind == "Aspire":
                cli(folder, kind, "Aspire with Blazor Identity, API and shared services", "CraftStarter.slnx")
            else:
                cli(folder, kind, "Blazor with Craft Identity, passkeys and account management")
        for name in ("LICENSE.txt", "Templates/README.md", "Templates/Craft.Templates.csproj.in"):
            shutil.copyfile(ROOT / name, work / Path(name).name.removesuffix(".in"))
        subprocess.run(["dotnet", "pack", "Craft.Templates.csproj", "-o", str(output.resolve()),
                        f"-p:Version={version}"], cwd=work, check=True)


    for package in output.rglob("*.nupkg"):
        with ZipFile(package) as archive:
            if archive.read("LICENSE.txt") != notice:
                raise ValueError(f"Unexpected license in {package}")
    (output / "VERSION").write_text(version + "\n")
    with (output / "SHA256SUMS").open("w", encoding="utf-8", newline="\n") as sums:
        for item in sorted(output.rglob("*")):
            if item.is_file() and item.name != "SHA256SUMS":
                sums.write(f"{hashlib.sha256(item.read_bytes()).hexdigest()}  {item.relative_to(output).as_posix()}\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    pack(args.feed, args.version, args.output)
