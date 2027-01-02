"""Create an independently restorable copy of FieldDesk from the verified Craft feed."""

import argparse
from pathlib import Path
import shutil
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Samples" / "Craft.FieldDesk"


def pack(feed, version, output):
    output.mkdir(parents=True, exist_ok=False)
    for name in ("Program.cs", "README.md", ".gitignore", "appsettings.json"):
        shutil.copy(SOURCE / name, output / name)
    for folder, suffixes in (("Components", [".razor"]), ("Data", [".cs"]), ("wwwroot", [".css", ".svg"])):
        for path in (SOURCE / folder).rglob("*"):
            if path.is_file() and path.suffix in suffixes:
                target = output / path.relative_to(SOURCE)
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy(path, target)
    shutil.copy(ROOT / "LICENSE.txt", output)
    project = ET.parse(SOURCE / "Craft.FieldDesk.csproj")
    props = project.find("PropertyGroup")
    ET.SubElement(props, "RestoreAdditionalProjectSources").text = (
        "$(MSBuildThisFileDirectory)CraftPackages;$(RestoreAdditionalProjectSources)")
    props.find("DefaultItemExcludes").text += ";CraftPackages/**"
    packages = {"Craft.Core", "Craft.Blazor.Components", "Craft.CSS", "Craft.Utilities"}
    for reference in project.iter("ProjectReference"):
        name = Path(reference.get("Include")).stem
        packages.add(name)
        reference.tag = "PackageReference"
        reference.set("Include", name)
        reference.set("Version", f"[{version}]")
    ET.indent(project, space="  ")
    project.write(output / "Craft.FieldDesk.csproj", encoding="utf-8")
    local = output / "CraftPackages"
    local.mkdir()
    for package in sorted(packages):
        shutil.copy(feed / f"{package}.{version}.nupkg", local)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    pack(args.feed, args.version, args.output)
