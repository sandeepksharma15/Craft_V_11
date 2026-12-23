from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one outbox coverage report, found {len(reports)}")

report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
expected = {"Craft.Outbox.OutboxFeature", "Craft.Outbox.OutboxExtensions",
            "Craft.Outbox.OutboxDispatcher`1", "Craft.Outbox.OutboxOptions",
            "Microsoft.Extensions.DependencyInjection.OutboxRegistration"}
if not expected <= classes:
    raise SystemExit(f"Missing outbox coverage: {expected - classes}")
print(f"Outbox lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Outbox branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or int(report.attrib["branches-valid"]) == 0
        or float(report.attrib["line-rate"]) < 0.95 or float(report.attrib["branch-rate"]) < 0.90):
    raise SystemExit("Outbox requires at least 95% line and 90% branch coverage")
