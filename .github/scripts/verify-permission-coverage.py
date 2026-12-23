from pathlib import Path
import sys
import xml.etree.ElementTree as ET

expected = {
    "core": {
        "Craft.Permissions": (0.90, 0.80),
        "Craft.Permissions.IdentityEF": (0.88, 0.70),
        "Craft.Permissions.Generators": (0.85, 0.50),
    },
    "web": {"Craft.Permissions.AspNetCore": (0.95, 0.60)},
}[sys.argv[2]]
reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one permission coverage report, found {len(reports)}")
packages = {package.attrib["name"]: package.attrib for package in ET.parse(reports[0]).findall(".//package")}
if not expected.keys() <= packages.keys():
    raise SystemExit(f"Missing permission coverage: {expected.keys() - packages.keys()}")
for name, (line, branch) in expected.items():
    actual = packages[name]
    print(f"{name}: lines {actual['line-rate']}, branches {actual['branch-rate']}")
    if float(actual["line-rate"]) < line or float(actual["branch-rate"]) < branch:
        raise SystemExit(f"{name} requires {line:.0%} line and {branch:.0%} branch coverage")
