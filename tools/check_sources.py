"""Check that every source file listed in the .csproj files exists.

The plugin itself builds against the Autodesk Navisworks API, which is not
available on GitHub runners, so CI uses this check to catch missing files.
"""
import glob
import os
import sys
import xml.etree.ElementTree as ET

NS = {"m": "http://schemas.microsoft.com/developer/msbuild/2003"}
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
missing = []
checked = 0
for proj in glob.glob(os.path.join(root, "**", "*.csproj"), recursive=True):
    tree = ET.parse(proj)
    base = os.path.dirname(proj)
    for tag in ("Compile", "Page", "Content", "None", "ProjectReference"):
        for el in tree.findall(f".//m:{tag}", NS) + tree.findall(f".//{tag}"):
            inc = el.get("Include", "")
            if not inc or "*" in inc:
                continue
            path = os.path.normpath(os.path.join(base, inc.replace("\\", os.sep)))
            checked += 1
            if not os.path.exists(path):
                missing.append(f"{os.path.relpath(proj, root)}: {inc}")
for m in missing:
    print("MISSING", m)
print(f"{checked} referenced files checked, {len(missing)} missing")
sys.exit(1 if missing else 0)
