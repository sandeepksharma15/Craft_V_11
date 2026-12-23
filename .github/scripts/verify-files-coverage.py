from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one file coverage report, found {len(reports)}")

report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
expected = {"Microsoft.Extensions.DependencyInjection.FileRegistration", "Craft.Files.FileService",
            "Craft.Files.LocalFileStorageProvider", "Craft.Files.FileNames", "Craft.Files.TenantFilePartition`1"}
if not expected <= classes:
    raise SystemExit(f"File coverage missing: {expected - classes}")

print(f"File lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"File branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
# Portable local filesystem operations have OS-specific branches and uncontrollable I/O races.
if (int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 0.90
        or float(report.attrib["branch-rate"]) < 0.90):
    raise SystemExit("Files require at least 90% line and branch coverage")
