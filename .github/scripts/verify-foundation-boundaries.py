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
