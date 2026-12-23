from pathlib import Path
import sys
import xml.etree.ElementTree as ET

directory = Path(sys.argv[1])
reports = list(directory.rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one email coverage report, found {len(reports)}")

report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
if directory.name == "email-jobs-coverage":
    expected = {"Craft.Emails.EmailQueue`1", "Craft.Emails.EmailDeliveryJob",
                "Microsoft.Extensions.DependencyInjection.EmailJobRegistration"}
    line_gate, branch_gate = 0.95, 0.90
else:
    expected = {"Craft.Emails.MailRequestValidation", "Craft.Emails.MailService",
                "Craft.Emails.SmtpEmailProvider", "Craft.Emails.SmtpEmailOptions",
                "Microsoft.Extensions.DependencyInjection.EmailRegistration"}
    line_gate, branch_gate = 0.90, 0.85

if not expected <= classes:
    raise SystemExit(f"Missing email coverage: {expected - classes}")
print(f"Email lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Email branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or int(report.attrib["branches-valid"]) == 0
        or float(report.attrib["line-rate"]) < line_gate or float(report.attrib["branch-rate"]) < branch_gate):
    raise SystemExit(f"Email requires at least {line_gate:.0%} line and {branch_gate:.0%} branch coverage")
