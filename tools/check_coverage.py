"""Check the Cobertura counts emitted by coverlet for each production assembly."""
import sys
from pathlib import Path
from xml.etree import ElementTree

reports = list(Path(sys.argv[1]).rglob("coverage.cobertura.xml"))
if len(reports) != 1:
    sys.exit(f"Expected one fresh coverage report, found {len(reports)}")
root = ElementTree.parse(reports[0]).getroot()
packages = root.findall("./packages/package")
if not packages or not int(root.attrib["lines-valid"]):
    sys.exit("No production lines were measured")
for package in packages:
    for metric in ("line-rate", "branch-rate"):
        rate = float(package.attrib[metric])
        print(f"{package.attrib['name']} {metric}: {rate:.2%}")
        if rate < .90:
            sys.exit("Required coverage is 90% for both lines and branches")
