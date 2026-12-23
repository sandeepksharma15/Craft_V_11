from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one notification coverage report, found {len(reports)}")

packages = {package.attrib["name"]: package for package in ET.parse(reports[0]).findall(".//package")}
thresholds = {
    "Craft.Notifications": (0.95, 0.90, {"Craft.Notifications.NotificationService`1", "Craft.Notifications.NotificationValidation"}),
    "Craft.Notifications.Jobs": (0.90, 0.85, {"Craft.Notifications.NotificationQueue`2", "Craft.Notifications.NotificationFeature",
        "Craft.Notifications.NotificationInbox`2", "Craft.Notifications.NotificationPreferences`2", "Craft.Notifications.InAppNotificationChannel`2"}),
    "Craft.Notifications.Emails": (0.95, 0.90, {"Craft.Notifications.EmailNotificationChannel`1"}),
}
for name, (line_gate, branch_gate, expected) in thresholds.items():
    if name not in packages:
        raise SystemExit(f"Missing {name} coverage")
    package = packages[name]
    classes = {item.attrib["name"] for item in package.findall(".//class")}
    lines, branches = float(package.attrib["line-rate"]), float(package.attrib["branch-rate"])
    print(f"{name}: {lines:.2%} line, {branches:.2%} branch coverage")
    if not expected <= classes or lines < line_gate or branches < branch_gate:
        raise SystemExit(f"{name}: requires all critical classes, {line_gate:.0%} lines and {branch_gate:.0%} branches")
