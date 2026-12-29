"""Source-level Android backup/transfer contract (#293), no SDK or device."""
import os
from pathlib import Path
import tempfile
import unittest
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "apps/mobile/android/app/src"
MANIFEST = Path("main/AndroidManifest.xml")
RULES = Path("main/res/xml/data_extraction_rules.xml")
ANDROID = "{http://schemas.android.com/apk/res/android}"
TOOLS = "{http://schemas.android.com/tools}"
EXPECTED_FLAGS = {
    ANDROID + "allowBackup": "false",
    ANDROID + "fullBackupContent": "false",
    ANDROID + "dataExtractionRules": "@xml/data_extraction_rules",
}
DOMAINS = frozenset({
    "root", "file", "database", "sharedpref",
    "device_root", "device_file", "device_database", "device_sharedpref",
})
SECTIONS = frozenset({"cloud-backup", "device-transfer"})


def require(condition, message):
    if not condition:
        raise ValueError(message)


def parse(path):
    try:
        return ET.parse(path).getroot()
    except (OSError, ET.ParseError) as error:
        raise ValueError("Invalid Android backup XML") from error


def check_backup_contract(source):
    # Conventional Android source sets and resource qualifiers can override
    # the main contract. Review any new manifest or same-name resource first.
    require(source.is_dir() and not source.is_symlink(), "Invalid Android source root")
    def unreadable(error):
        raise ValueError("Android source path not readable") from error

    manifests, rules_files = set(), set()
    for current, dirs, names in os.walk(source, followlinks=False, onerror=unreadable):
        root = Path(current)
        require(not any((root / name).is_symlink() for name in dirs),
                "Symlink source directory")
        for name in names:
            if name not in ("AndroidManifest.xml", "data_extraction_rules.xml"):
                continue
            path = root / name
            require(path.is_file() and not path.is_symlink(), "Invalid backup source file")
            (manifests if name == "AndroidManifest.xml" else rules_files).add(
                path.relative_to(source))
    require(manifests == {MANIFEST}, "Unexpected Android manifest source set")
    require(rules_files == {RULES}, "Unexpected Android backup resource override")

    manifest = parse(source / MANIFEST)
    applications = manifest.findall("application")
    require(manifest.tag == "manifest" and len(applications) == 1
            and len(list(manifest.iter("application"))) == 1,
            "Expected one main application")
    app = applications[0]
    require(all(app.get(key) == value for key, value in EXPECTED_FLAGS.items()),
            "Android backup flags differ")
    require(ANDROID + "backupAgent" not in app.attrib
            and not any(key.startswith(TOOLS) for key in app.attrib),
            "Android backup agent or manifest merge override")
    rules = parse(source / RULES)
    require(rules.tag == "data-extraction-rules" and not rules.attrib
            and not (rules.text or "").strip(), "Invalid extraction root")
    sections = list(rules)
    require(len(sections) == len(SECTIONS)
            and {part.tag for part in sections} == SECTIONS,
            "Expected exactly cloud backup and device transfer")
    for section in sections:
        require(not section.attrib and not (section.text or "").strip()
                and not (section.tail or "").strip(),
                "Unexpected extraction section metadata")
        entries = list(section)
        require(len(entries) == len(DOMAINS), "Expected eight full exclusions")
        seen = set()
        for entry in entries:
            require(entry.tag == "exclude" and set(entry.attrib) == {"domain", "path"}
                    and entry.get("path") == "." and not list(entry)
                    and not (entry.text or "").strip()
                    and not (entry.tail or "").strip(),
                    "Expected only whole-domain exclusions")
            domain = entry.get("domain")
            require(domain in DOMAINS and domain not in seen,
                    "Unknown or duplicate exclusion domain")
            seen.add(domain)
        require(seen == DOMAINS, "Missing backup exclusion domain")


class AndroidBackupContract(unittest.TestCase):
    def test_exact_repository_sources(self):
        check_backup_contract(SOURCE)


class AndroidBackupMutations(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.source = Path(scratch.name)
        self.original = {}
        for path in (MANIFEST, RULES):
            data = (SOURCE / path).read_bytes()
            self.original[path] = data
            target = self.source / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        check_backup_contract(self.source)

    def rejected(self, path, change, message):
        target = self.source / path
        root = ET.fromstring(self.original[path])
        change(root)
        try:
            target.write_bytes(ET.tostring(root, encoding="utf-8"))
            with self.assertRaisesRegex(ValueError, message):
                check_backup_contract(self.source)
        finally:
            target.write_bytes(self.original[path])

    def test_each_manifest_flag_changed_or_missing(self):
        for key in EXPECTED_FLAGS:
            for replacement in ("true", None):
                with self.subTest(key=key, replacement=replacement):
                    def change(root):
                        app = root.find("application")
                        if replacement is None:
                            del app.attrib[key]
                        else:
                            app.set(key, replacement)
                    self.rejected(MANIFEST, change, "backup flags differ")

    def test_backup_agent_and_manifest_merge_override(self):
        for key, value in ((ANDROID + "backupAgent", ".Unexpected"),
                           (TOOLS + "node", "replace"),
                           (TOOLS + "replace", "android:allowBackup")):
            with self.subTest(key=key):
                self.rejected(MANIFEST, lambda root: root.find("application").set(key, value),
                              "backup agent or manifest merge override")

    def test_multiple_application_elements_rejected(self):
        self.rejected(MANIFEST, lambda root: ET.SubElement(root, "application"),
                      "Expected one main application")

    def test_either_backup_section_missing_or_duplicated(self):
        for section in sorted(SECTIONS):
            with self.subTest(section=section):
                self.rejected(RULES, lambda root: root.remove(root.find(section)),
                              "Expected exactly cloud backup and device transfer")
                self.rejected(RULES, lambda root: ET.SubElement(root, section),
                              "Expected exactly cloud backup and device transfer")

    def test_each_exclusion_required_in_both_sections(self):
        for section in sorted(SECTIONS):
            for domain in sorted(DOMAINS):
                with self.subTest(section=section, domain=domain):
                    def change(root):
                        part = root.find(section)
                        part.remove(next(entry for entry in part if entry.get("domain") == domain))
                    self.rejected(RULES, change, "Expected eight full exclusions")

    def test_includes_partial_paths_and_extra_attributes_rejected(self):
        for section in sorted(SECTIONS):
            for alteration in ("include", "partial", "attribute"):
                with self.subTest(section=section, alteration=alteration):
                    def change(root):
                        entry = root.find(section)[0]
                        if alteration == "include":
                            entry.tag = "include"
                        elif alteration == "partial":
                            entry.set("path", "profiles")
                        else:
                            entry.set("requireFlags", "clientSideEncryption")
                    self.rejected(RULES, change, "Expected only whole-domain exclusions")

    def test_duplicates_unknown_domains_and_extra_exclusions_rejected(self):
        for section in sorted(SECTIONS):
            for replacement in ("duplicate", "unknown", "extra"):
                with self.subTest(section=section, replacement=replacement):
                    def change(root):
                        part = root.find(section)
                        if replacement == "extra":
                            ET.SubElement(part, "exclude", {"domain": "external", "path": "."})
                        else:
                            part[1].set("domain", part[0].get("domain")
                                        if replacement == "duplicate" else "unexpected")
                    message = ("Expected eight full exclusions" if replacement == "extra"
                               else "Unknown or duplicate exclusion domain")
                    self.rejected(RULES, change, message)

    def test_other_manifest_sources_rejected(self):
        for variant in ("debug", "profile", "release", "custom"):
            with self.subTest(variant=variant):
                path = self.source / variant / "AndroidManifest.xml"
                path.parent.mkdir()
                try:
                    path.write_bytes(self.original[MANIFEST])
                    with self.assertRaisesRegex(ValueError, "Unexpected Android manifest source set"):
                        check_backup_contract(self.source)
                finally:
                    path.unlink()
                    path.parent.rmdir()

    def test_variant_and_resource_qualifier_overrides_rejected(self):
        for name in ("debug/res/xml/data_extraction_rules.xml",
                     "profile/res/xml/data_extraction_rules.xml",
                     "main/res/xml-v31/data_extraction_rules.xml"):
            with self.subTest(name=name):
                path = self.source / name
                path.parent.mkdir(parents=True)
                try:
                    path.write_bytes(self.original[RULES])
                    with self.assertRaisesRegex(ValueError, "Unexpected Android backup resource override"):
                        check_backup_contract(self.source)
                finally:
                    path.unlink()

    def test_extraction_metadata_or_nested_content_rejected(self):
        for section in sorted(SECTIONS):
            with self.subTest(section=section):
                self.rejected(RULES, lambda root: root.find(section).set("unexpected", "true"),
                              "Unexpected extraction section metadata")
                self.rejected(RULES, lambda root: ET.SubElement(root.find(section)[0], "include"),
                              "Expected only whole-domain exclusions")
        self.rejected(RULES, lambda root: root.set("unexpected", "true"),
                      "Invalid extraction root")

    def test_symlink_variant_or_resource_rejected(self):
        variant = self.source / "debug"
        variant.symlink_to(self.source / "main", target_is_directory=True)
        try:
            with self.assertRaisesRegex(ValueError, "Symlink source directory"):
                check_backup_contract(self.source)
        finally:
            variant.unlink()
        override = self.source / "main/res/xml-v31/data_extraction_rules.xml"
        override.parent.mkdir()
        override.symlink_to(self.source / RULES)
        try:
            with self.assertRaisesRegex(ValueError, "Invalid backup source file"):
                check_backup_contract(self.source)
        finally:
            override.unlink()

    def test_malformed_xml_rejected(self):
        for relative in (MANIFEST, RULES):
            with self.subTest(relative=relative):
                target = self.source / relative
                try:
                    target.write_bytes(b"<broken")
                    with self.assertRaisesRegex(ValueError, "Invalid Android backup XML"):
                        check_backup_contract(self.source)
                finally:
                    target.write_bytes(self.original[relative])


if __name__ == "__main__":
    unittest.main()
