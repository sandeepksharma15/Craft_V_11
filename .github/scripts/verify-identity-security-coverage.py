from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one durable security coverage report, found {len(reports)}")
report = ET.parse(reports[0]).getroot()
classes = report.findall(".//class")
expected = {
    "Craft.IdentityEF.Security.EfRefreshSessionStore`5",
    "Craft.IdentityEF.Security.EfTokenRevocationStore`1",
    "Craft.IdentityEF.Security.IdentityTenantStore`5",
    "Craft.IdentityEF.Security.IdentitySessions`2",
    "Craft.IdentityEF.Security.CraftSecurityDbContext`4",
}
reported = {item.attrib["name"] for item in classes}
if not expected <= reported:
    raise SystemExit(f"Missing durable security coverage: {expected - reported}")
for item in classes:
    missing = [line.attrib["number"] for line in item.findall("./lines/line") if int(line.attrib["hits"]) == 0]
    if missing:
        print(f"{item.attrib['name']}: uncovered lines={missing}")
print(f"Durable security lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Durable security branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 0.90 or float(report.attrib["branch-rate"]) < 0.80:
    raise SystemExit("Durable security requires at least 90% line and 80% branch coverage")
