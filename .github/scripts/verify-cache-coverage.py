from pathlib import Path
import sys
import xml.etree.ElementTree as ET

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura*.xml"))
if len(reports) != 1:
    raise SystemExit(f"Expected one cache coverage report, found {len(reports)}")
report = ET.parse(reports[0]).getroot()
classes = {item.attrib["name"] for item in report.findall(".//class")}
expected = {"Craft.Cache.CacheKey", "Craft.Cache.CachePartition", "Craft.Cache.CacheStore", "Craft.Cache.CacheService"}
if not expected <= classes:
    raise SystemExit(f"Cache coverage missing: {expected - classes}")
print(f"Cache lines: {report.attrib['lines-covered']}/{report.attrib['lines-valid']}")
print(f"Cache branches: {report.attrib['branches-covered']}/{report.attrib['branches-valid']}")
if (int(report.attrib["lines-valid"]) == 0 or float(report.attrib["line-rate"]) < 1.0
        or float(report.attrib["branch-rate"]) < 1.0):
    raise SystemExit("Cache requires complete line and branch coverage")
