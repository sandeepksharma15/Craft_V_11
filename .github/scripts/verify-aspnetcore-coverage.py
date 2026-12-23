from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one ASP.NET coverage report, found {len(reports)}")
report = ET.parse(reports[0]).getroot()
classes = report.findall(".//class")
expected = {
    "Craft.AspNetCore.Errors.CraftExceptionHandler",
    "Craft.AspNetCore.Errors.ProblemResponse",
    "Craft.AspNetCore.Results.ResultHttpExtensions",
    "Microsoft.Extensions.DependencyInjection.AspNetCoreRegistration",
    "Craft.AspNetCore.Logging.RequestLoggingMiddleware",
    "Microsoft.AspNetCore.Builder.RequestLoggingExtensions",
    "Microsoft.Extensions.DependencyInjection.RequestLoggingRegistration",
}
reported = {item.attrib["name"] for item in classes}
if not expected <= reported:
    raise SystemExit(f"Missing ASP.NET coverage: {expected - reported}")

print(f"ASP.NET lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"ASP.NET branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 0.95 or float(report.attrib["branch-rate"]) < 0.90:
    raise SystemExit("Shared ASP.NET integration requires 95% line and 90% branch coverage")
