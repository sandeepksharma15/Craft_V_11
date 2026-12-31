"""Verify the local feed contains exactly the intended Craft source packages."""
import argparse
from pathlib import Path
import xml.etree.ElementTree as ET
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = {project.stem: project for project in (ROOT / "Source").glob("*/*/*.csproj")}
GENERATOR = "Craft.Permissions.Generators"


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def references(project):
    tree = ET.parse(project)
    return {
        Path(reference.attrib["Include"].replace("\\", "/")).stem
        for reference in tree.findall(".//ProjectReference")
    }


def verify_package(path, version):
    with ZipFile(path) as archive:
        names = set(archive.namelist())
        spec = next(name for name in names if name.endswith(".nuspec"))
        metadata = ET.fromstring(archive.read(spec)).find("{*}metadata")
        package_id = metadata.findtext("{*}id")
        prefix = package_id + ": "

        require(package_id in PROJECTS, prefix + "unexpected package")
        require(metadata.findtext("{*}version") == version, prefix + "incorrect version")
        require(metadata.findtext("{*}authors") == "Sandeep SHARMA", prefix + "incorrect authors")
        require(metadata.findtext("{*}readme") == "README.md" and "README.md" in names,
                prefix + "missing package README")
        require(metadata.findtext("{*}license") == "LICENSE.txt" and "LICENSE.txt" in names,
                prefix + "missing repository license")
        require(archive.read("LICENSE.txt") == (ROOT / "LICENSE.txt").read_bytes(),
                prefix + "license differs from repository")
        require(metadata.find("{*}repository") is not None, prefix + "missing repository metadata")

        dependencies = {
            dependency.attrib["id"]: dependency.attrib["version"]
            for dependency in metadata.findall("{*}dependencies//{*}dependency")
        }
        craft_dependencies = {name: value for name, value in dependencies.items() if name.startswith("Craft.")}
        require(set(craft_dependencies) == references(PROJECTS[package_id]),
                prefix + f"internal dependency mismatch: {craft_dependencies}")
        for name, constraint in craft_dependencies.items():
            require(constraint.replace(" ", "") in (version, f"[{version}]", f"[{version},)"),
                    prefix + f"{name} uses unexpected version constraint {constraint}")

        for reference in ET.parse(PROJECTS[package_id]).findall(".//PackageReference"):
            if reference.get("PrivateAssets", reference.findtext("PrivateAssets")) != "all":
                require(reference.attrib["Include"] in dependencies,
                        prefix + f"missing dependency {reference.attrib['Include']}")

        if package_id == GENERATOR:
            require(not dependencies, prefix + "the compiler analyzer must have no package dependencies")
            require(f"analyzers/dotnet/cs/{package_id}.dll" in names, prefix + "missing analyzer")
            require(not any(name.startswith("lib/") and name.endswith(".dll") for name in names),
                    prefix + "analyzer leaked into runtime libraries")
        else:
            require(f"lib/net11.0/{package_id}.dll" in names, prefix + "missing library")
            require(not any(name.startswith("lib/") and name.endswith(".dll")
                            and Path(name).stem != package_id for name in names),
                    prefix + "package embeds another assembly instead of declaring a dependency")

        if package_id == "Craft.Expressions":
            require("buildTransitive/Craft.Expressions.props" in names, prefix + "missing transitive imports")
        if package_id == "Craft.Blazor.Application":
            require(any(name.endswith("/workspace.css") for name in names), prefix + "missing workspace stylesheet")
        if package_id == "Craft.Blazor.CSS":
            require(any(name.endswith("/grid.js") for name in names), prefix + "missing grid download module")
            require(any(name.endswith("/navigation.js") for name in names), prefix + "missing navigation module")
            require(any(name.endswith("/rich-text.js") for name in names), prefix + "missing rich text module")
            require(any(name.endswith("/numeric.js") for name in names), prefix + "missing numeric input module")
        if package_id == "Craft.CSS":
            require(any(name.endswith("/craft.css") for name in names), prefix + "missing Craft.CSS asset")
            for asset in ("craft.config.css", "craft.config.advanced.css"):
                require(any(name.endswith("/" + asset) for name in names), prefix + "missing " + asset)
        if package_id == "Craft.Blazor":
            require(any(name.endswith("/browser-api.js") for name in names), prefix + "missing browser asset")

        print(prefix + "package verified")
        return package_id


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    args = parser.parse_args()

    notice = (ROOT / "LICENSE.txt").read_text()
    require("[year]" not in notice and "[fullname]" not in notice, "Complete the license before packing")
    verified = set()
    for package in sorted(args.feed.glob("*.nupkg")):
        package_id = verify_package(package, args.version)
        require(package_id not in verified, f"Duplicate package: {package_id}")
        verified.add(package_id)

    require(verified == set(PROJECTS), f"Missing packages: {sorted(set(PROJECTS) - verified)}")
    print(f"Verified all {len(verified)} Craft packages at {args.version}.")


if __name__ == "__main__":
    main()
