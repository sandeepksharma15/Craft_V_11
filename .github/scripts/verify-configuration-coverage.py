from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one configuration coverage report, found {len(reports)}")
report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
if "Craft.Configuration.ConfigurationRegistration" not in classes:
    raise SystemExit("Configuration registration coverage missing")
print(f"Configuration lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Configuration branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 1.0
        or float(report.attrib["branch-rate"]) < 1.0):
    raise SystemExit("Configuration requires complete line and branch coverage")
