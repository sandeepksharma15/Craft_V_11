from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one tenancy coverage report, found {len(reports)}")
report = ET.parse(reports[0]).getroot()
classes = report.findall(".//class")
expected = {
    "Craft.MultiTenant.TenantMiddleware`1",
    "Craft.MultiTenant.TenantContext`1",
    "Craft.MultiTenant.InMemoryTenantStore`1",
    "Craft.MultiTenant.TenantDatabaseRegistration",
    "Microsoft.Extensions.DependencyInjection.TenantServiceRegistration",
}
reported = {item.attrib["name"] for item in classes}
if not expected <= reported:
    raise SystemExit(f"Missing tenant coverage: {expected - reported}")
print(f"Tenant lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Tenant branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 0.90 or float(report.attrib["branch-rate"]) < 0.80:
    raise SystemExit("Tenant hosting and routing require 90% line and 80% branch coverage")
