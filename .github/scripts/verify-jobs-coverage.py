from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one jobs coverage report, found {len(reports)}")

report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
expected = {"Craft.Jobs.JobScheduler`1", "Craft.Jobs.JobPublisher`2",
            "Craft.Jobs.JobRegistry`1", "Craft.Jobs.JobRegistrationBuilder`1",
            "Craft.Jobs.TenantJobScope`2", "Craft.Jobs.TenantJobWorker`3",
            "Craft.Jobs.JobHostedWorker`1",
            "Microsoft.Extensions.DependencyInjection.JobServiceRegistration",
            "Microsoft.Extensions.DependencyInjection.JobWorkerRegistration"}
if not expected <= classes:
    raise SystemExit(f"Missing jobs coverage: {expected - classes}")
print(f"Jobs lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Jobs branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or int(report.attrib["branches-valid"]) == 0
        or float(report.attrib["line-rate"]) < 0.95 or float(report.attrib["branch-rate"]) < 0.90):
    raise SystemExit("Jobs requires at least 95% line and 90% branch coverage")
