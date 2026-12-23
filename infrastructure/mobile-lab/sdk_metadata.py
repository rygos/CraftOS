"""Materialize local package descriptors from exact archived vendor metadata.

The official ZIPs are verified separately before this runs. This does not
install packages, accept licenses or substitute any archive/revision.
"""
from pathlib import Path
import hashlib
import json
import sys
import xml.etree.ElementTree as ET

COMMON = "http://schemas.android.com/repository/android/common/01"
COMMON2 = "http://schemas.android.com/repository/android/common/02"
XSI = "http://www.w3.org/2001/XMLSchema-instance"
ET.register_namespace("common", COMMON)
ET.register_namespace("xsi", XSI)
ET.register_namespace("common2", COMMON2)


def materialize(sdk: Path, lock: Path, snapshot: Path):
    metadata = json.loads(snapshot.read_text())
    rows = {}
    for line in lock.read_text().splitlines():
        sha, size, dest, archive, embedded = line.split()
        assert dest not in rows
        rows[dest] = (sha, int(size), archive, embedded)
    assert len(rows) == len(metadata["packages"])
    seen = set()
    for package in metadata["packages"]:
        dest = package["path"].replace(";", "/")
        assert dest not in seen and dest in rows
        seen.add(dest)
        assert rows[dest] == (
            package["sha1"], package["bytes"], package["archive"], package["embedded_revision"]
        )
        licence = metadata["licenses"][package["license"]]
        assert hashlib.sha256(licence["text"].encode()).hexdigest() == licence["sha256"]
        package_file = sdk / dest / "package.xml"
        assert package_file.parent.is_dir()
        if package_file.exists():
            # Preserve metadata provided in the verified vendor archive.
            local = ET.parse(package_file).getroot().find("localPackage")
            assert local is not None and local.get("path") == package["path"]
            actual_revision = local.find("revision")
            assert actual_revision is not None
            actual = tuple(int(c.text) for c in actual_revision if c.tag in ("major", "minor", "micro"))
            expected = tuple(int(v) for v in package["revision"].values())
            embedded = tuple(int(v) for v in package["embedded_revision"].split("."))
            normalize = lambda values: values + (0,) * (3 - len(values))
            assert normalize(actual) in (normalize(expected), normalize(embedded))
            continue
        is_current_image = package.get("local_schema") == "sys-img2/05"
        if package.get("local_schema") is not None:
            assert is_current_image and package["path"] == "system-images;android-34;default;x86_64"
        root_namespace = COMMON2 if is_current_image else COMMON
        root = ET.Element(f"{{{root_namespace}}}repository", {
            "xmlns:generic": "http://schemas.android.com/repository/android/generic/01",
            "xmlns:sdk": "http://schemas.android.com/sdk/android/repo/repository2/01",
            "xmlns:sys-img": "http://schemas.android.com/sdk/android/repo/sys-img2/" + ("05" if is_current_image else "01"),
        })
        ET.SubElement(root, "license", {
            "id": package["license"], "type": licence["type"]
        }).text = licence["text"]
        local = ET.SubElement(root, "localPackage", {"path": package["path"], "obsolete": "false"})
        local.append(ET.fromstring(package["type_details"]))
        revision = ET.SubElement(local, "revision")
        for key, value in package["revision"].items():
            ET.SubElement(revision, key).text = value
        ET.SubElement(local, "display-name").text = package["display_name"]
        ET.SubElement(local, "uses-license", {"ref": package["license"]})
        if package["dependencies"]:
            local.append(ET.fromstring(package["dependencies"]))
        ET.ElementTree(root).write(package_file, encoding="UTF-8", xml_declaration=True)
        print(f"Vendor local metadata: {package['path']}")
    assert seen == set(rows)


if __name__ == "__main__":
    materialize(*(Path(value) for value in sys.argv[1:]))
