from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one logging coverage report, found {len(reports)}")

report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
if "Microsoft.Extensions.DependencyInjection.LoggingRegistration" not in classes:
    raise SystemExit("Logging registration coverage missing")

print(f"Logging lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Logging branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or int(report.attrib["branches-valid"]) == 0
        or float(report.attrib["line-rate"]) < 1.0 or float(report.attrib["branch-rate"]) < 1.0):
    raise SystemExit("Logging registration requires complete line and branch coverage")
