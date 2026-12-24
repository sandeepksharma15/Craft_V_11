"""Compile and exercise Craft packages from a clean workspace outside the checkout."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = {project.stem: project for project in (ROOT / "Source").glob("*/*/*.csproj")}
QUICKSTART = Path("Samples/Craft.Quickstart/Craft.Quickstart.csproj")
QUICKSTART_TESTS = Path("Tests/Samples/Craft.Quickstart.Tests/Craft.Quickstart.Tests.csproj")
PROBE = Path("Tests/Packaging/PackageProbe/PackageProbe.csproj")
NUGET_ORG = "https://api.nuget.org/v3/index.json"


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def craft_closure(names):
    packages = set()
    while names:
        name = names.pop()
        if name in packages:
            continue
        packages.add(name)
        tree = ET.parse(PROJECTS[name])
        names.update(Path(item.attrib["Include"].replace("\\", "/")).stem
                     for item in tree.findall(".//ProjectReference"))
    return packages


def nuget_config(workspace, feed):
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="craft-local", value=str(feed))
    ET.SubElement(sources, "add", key="nuget.org", value=NUGET_ORG)

    mapping = ET.SubElement(config, "packageSourceMapping")
    ET.SubElement(mapping, "clear")
    local = ET.SubElement(mapping, "packageSource", key="craft-local")
    ET.SubElement(local, "package", pattern="Craft.*")
    public = ET.SubElement(mapping, "packageSource", key="nuget.org")
    ET.SubElement(public, "package", pattern="*")

    audit = ET.SubElement(config, "auditSources")
    ET.SubElement(audit, "clear")
    ET.SubElement(audit, "add", key="nuget.org", value=NUGET_ORG)

    path = workspace / "NuGet.Config"
    ET.ElementTree(config).write(path, encoding="utf-8", xml_declaration=True)
    return path


def copy_project(workspace, path):
    shutil.copytree(ROOT / path.parent, workspace / path.parent,
                    ignore=shutil.ignore_patterns("bin", "obj"))


def package_quickstart(workspace, version):
    project = workspace / QUICKSTART
    tree = ET.parse(project)
    names = set()
    for group in tree.findall("ItemGroup"):
        for reference in group.findall("ProjectReference"):
            name = Path(reference.attrib["Include"].replace("\\", "/")).stem
            require(name in PROJECTS, f"Unknown Quickstart dependency: {name}")
            names.add(name)
            group.remove(reference)
            ET.SubElement(group, "PackageReference", Include=name, Version=f"[{version}]")
    require(names == {"Craft.Controllers", "Craft.HttpServices", "Craft.Blazor.Primitives"},
            f"Unexpected Quickstart direct dependencies: {names}")
    ET.indent(tree)
    tree.write(project, encoding="utf-8", xml_declaration=True)
    return craft_closure(names)


def verify_assets(workspace, project, expected, version, allowed_projects=()):
    assets = json.loads((workspace / project.parent / "obj/project.assets.json").read_text())
    actual = set()
    for library, details in assets["libraries"].items():
        name, resolved = library.split("/", 1)
        if details["type"] == "project":
            require(name in allowed_projects, f"{project}: unexpected project reference {library}")
        elif name.startswith("Craft."):
            require(details["type"] == "package" and resolved == version,
                    f"{project}: unexpected Craft resolution {library}")
            actual.add(name)

    require(actual == expected, f"{project}: package graph differs: {sorted(actual ^ expected)}")
    print(f"{project}: resolved {len(actual)} Craft packages, all at {version}.")


def dotnet(workspace, *args):
    environment = os.environ.copy()
    environment["NUGET_PACKAGES"] = str(workspace / "packages")
    subprocess.run(["dotnet", *map(str, args)], cwd=workspace, env=environment, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    args = parser.parse_args()

    feed = args.feed.resolve()
    require(feed.is_dir(), f"Package feed does not exist: {feed}")

    with tempfile.TemporaryDirectory(prefix="craft-package-consumer-") as directory:
        workspace = Path(directory).resolve()
        require(ROOT != workspace and ROOT not in workspace.parents, "Consumer must be outside the checkout")
        for parent in [workspace, *workspace.parents]:
            require(not any((parent / name).exists() for name in ("Directory.Build.props", "Directory.Build.targets")),
                    f"External workspace inherits unexpected MSBuild settings from {parent}")

        copy_project(workspace, QUICKSTART)
        copy_project(workspace, QUICKSTART_TESTS)
        copy_project(workspace, PROBE)
        shutil.copy2(ROOT / "global.json", workspace / "global.json")
        shutil.copy2(ROOT / "Tests/testconfig.json", workspace / "Tests/testconfig.json")
        shutil.copy2(ROOT / "Tests/Directory.Build.props", workspace / "Tests/Directory.Build.props")
        config = nuget_config(workspace, feed)

        expected = package_quickstart(workspace, args.version)
        dotnet(workspace, "restore", QUICKSTART_TESTS, "--configfile", config)
        verify_assets(workspace, QUICKSTART, expected, args.version)
        verify_assets(workspace, QUICKSTART_TESTS, expected, args.version, ("Craft.Quickstart",))
        dotnet(workspace, "test", "--project", QUICKSTART_TESTS, "--configuration", "Release", "--no-restore")
        dotnet(workspace, "run", "--project", QUICKSTART, "--configuration", "Release", "--no-build")

        version_property = f"-p:CraftPackageVersion={args.version}"
        dotnet(workspace, "restore", PROBE, "--configfile", config, version_property)
        probe_names = {item.attrib["Include"] for item in ET.parse(workspace / PROBE).findall(".//PackageReference")}
        verify_assets(workspace, PROBE, craft_closure(probe_names), args.version)
        output = workspace / "published"
        dotnet(workspace, "publish", PROBE, "--configuration", "Release", "--no-restore",
               "--output", output, version_property)
        require(not (output / "Craft.Permissions.Generators.dll").exists(), "Analyzer leaked into published output")
        asset = output / "wwwroot/_content/Craft.Blazor/browser-api.js"
        require(asset.is_file() and asset.read_bytes() ==
                (ROOT / "Source/UI/Craft.Blazor/wwwroot/browser-api.js").read_bytes(),
                "Craft.Blazor static web asset missing or changed during package-based publish")
        dotnet(workspace, output / "PackageProbe.dll")
        print("External Quickstart, xUnit tests, optional analyzer/imports and published static asset verified.")


if __name__ == "__main__":
    main()
