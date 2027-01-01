"""Check both delivery formats outside the checkout without touching the user's installed templates."""

import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
import traceback
import xml.etree.ElementTree as ET
from zipfile import ZipFile

from check_host import verify_host
from verify_accounts import verify_accounts
from verify_enterprise import verify_enterprise
from verify_modules import install


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def check_zip(path, name, project):
    with ZipFile(path) as archive:
        manifest = ET.fromstring(archive.read("Craft.vstemplate"))
        data = manifest.find("{*}TemplateData")
        for key in ("Icon", "PreviewImage"):
            require(data.findtext("{*}" + key) in archive.namelist(), f"{path}: missing {key}")
        root = manifest.find("{*}TemplateContent/{*}Project")
        entries = [(root.attrib["File"], root.attrib["TargetFileName"], root)]

        def collect(node, parent):
            for child in node:
                if child.tag.endswith("}Folder"):
                    collect(child, parent / child.attrib["Name"])
                else:
                    source = (parent / child.text).as_posix()
                    entries.append((source, source, child))

        collect(root, Path())
        targets = set()
        for source, target, node in entries:
            content = archive.read(source)
            if node.attrib.get("ReplaceParameters") == "true":
                content = content.replace(b"$safeprojectname$", name.encode())
            target = target.replace("$safeprojectname$", name)
            emitted = (project / target).read_bytes()
            if not target.endswith(".nupkg"):
                content = content.decode("utf-8-sig").replace("\r\n", "\n")
                emitted = emitted.decode("utf-8-sig").replace("\r\n", "\n")
                require("@@" not in content and "$safeprojectname$" not in content, f"Unresolved token in {target}")
            require(content == emitted, f"{path}: mismatched output for {target}")
            targets.add(target)
        actual = {item.relative_to(project).as_posix() for item in project.rglob("*")
                  if item.is_file() and item.relative_to(project).parts[0] not in ("obj", "bin")}
        require(targets == actual, f"{path}: output differs by {targets ^ actual}")


def verify(kit, version):
    if (kit / "VERSION").read_text().strip() != version:
        raise ValueError("Kit version mismatch")
    checksums = (kit / "SHA256SUMS").read_text().splitlines()
    actual = [f"{hashlib.sha256(item.read_bytes()).hexdigest()}  {item.relative_to(kit).as_posix()}"
              for item in sorted(kit.rglob("*")) if item.is_file() and item.name != "SHA256SUMS"]
    if sorted(checksums) != sorted(actual):
        raise ValueError("Kit contents differ from the packaged manifest")
    with tempfile.TemporaryDirectory() as temp:
        home = Path(temp)
        env = dict(os.environ, DOTNET_CLI_HOME=temp, HOME=temp, USERPROFILE=temp,
                   DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")

        def dotnet(*args):
            subprocess.run(["dotnet", *args], cwd=home, env=env, check=True)

        dotnet("new", "install", str(kit / f"Craft.Templates.{version}.nupkg"))
        generate = install(kit, version, home, env)
        verify_enterprise(home, dotnet, env, generate)
        for aspire in (False, True):
            verify_accounts(home, dotnet, env, aspire, generate)
        for kind in ("Dashboard", "Portal", "Focus"):
            name = f"Trail.{kind}"
            project = home / name
            dotnet("new", f"craft-{kind.lower()}", "-n", name, "-o", str(project))
            check_zip(kit / f"Craft.Blazor.{kind}.zip", name, project)
            generate(project)
            published = home / "publish" / kind
            dotnet("publish", str(project), "-c", "Release", "-o", str(published))
            for file in (name + ".dll", "wwwroot/_content/Craft.CSS/craft.css",
                         "wwwroot/_content/Craft.Blazor.CSS/feedback.js", "wwwroot/starter.css", "wwwroot/brand.css", "wwwroot/_content/Craft.Blazor.Application/workspace.css"):
                require((published / file).is_file(), f"Missing {file}")
            require(not list(published.rglob("*.nupkg")), "Local package feed leaked into publish output")
            verify_host(published / (name + ".dll"), env, kind == "Dashboard")
            print(f"{kind} verified", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("kit", type=Path)
    parser.add_argument("version")
    args = parser.parse_args()
    try:
        verify(args.kit.resolve(), args.version)
    except Exception as error:
        if os.getenv("GITHUB_ACTIONS"):
            frames = traceback.extract_tb(error.__traceback__)
            for frame in frames:
                path = Path(frame.filename)
                if path.parent == Path(__file__).resolve().parent:
                    print(f"::error file=Templates/{path.name},line={frame.lineno}::{type(error).__name__} in {frame.name}")
        raise
