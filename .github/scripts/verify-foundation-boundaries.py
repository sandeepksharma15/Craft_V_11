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
