#!/usr/bin/env python3
"""Read only pinned-build-tools output for the disposable inert QA APK."""
import hashlib
import json
from pathlib import Path
import re
import stat
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

ANDROID = "{http://schemas.android.com/apk/res/android}"
SDK = Path("/opt/android")
TOOLS = SDK / "build-tools/36.0.0"
ANALYZER = SDK / "cmdline-tools/24.0/bin/apkanalyzer"
LABEL = "CraftOS HTTPS-Testkanal (QA)"
RULES = "res/xml/data_extraction_rules.xml"
DOMAINS = {"root", "file", "database", "sharedpref", "device_root", "device_file",
           "device_database", "device_sharedpref"}


def require(value):
    if not value:
        raise ValueError()


def run(*args, limit=8 * 1024 * 1024):
    result = subprocess.run([str(x) for x in args], capture_output=True, timeout=90)
    require(result.returncode == 0 and 0 < len(result.stdout) <= limit)
    return result.stdout.decode("utf-8", errors="strict")


def xml(text):
    require("<!DOCTYPE" not in text and "<!ENTITY" not in text)
    return ET.fromstring(text)


def a(element, name):
    return element.get(ANDROID + name)


def main(apk, defines):
    stage = "APK identity"
    try:
        meta = apk.lstat()
        require(stat.S_ISREG(meta.st_mode) and meta.st_nlink == 1 and
                0 < meta.st_size <= 512 * 1024 * 1024 and not apk.is_symlink())
        config = json.loads(defines.read_text(encoding="ascii"))
        run_id = config["CRAFTOS_QA_RUN"]
        require(re.fullmatch(r"[a-f0-9]{32}", run_id))
        package = "de.craftos.mobile_lab_https.r" + run_id
        activity = package + ".MainActivity"
        signature_permission = package + ".DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION"
        require(set(config) == {"CRAFTOS_QA_RUN", "CRAFTOS_QA_CA_PEM_B64", "CRAFTOS_QA_CA_SHA256"})

        stage = "pinned aapt2 badging"
        badging = run(TOOLS / "aapt2", "dump", "badging", apk)
        def lines(prefix):
            return [line for line in badging.splitlines() if line.startswith(prefix)]
        require(len(lines("package: ")) == 1 and
                re.match(r"package: name='" + re.escape(package) + r"' ", lines("package: ")[0]))
        require(lines("application-label:") == ["application-label:'" + LABEL + "'"])
        require(len(lines("launchable-activity: ")) == 1 and
                re.match(r"launchable-activity: name='" + re.escape(activity) + r"'(?: |$)",
                         lines("launchable-activity: ")[0]))
        require(lines("application-debuggable") == ["application-debuggable"])
        perms = []
        for line in lines("uses-permission: "):
            match = re.fullmatch(r"uses-permission: name='([^']+)'(?: .*)?", line)
            require(match is not None)
            perms.append(match[1])
        require(len(perms) == len(set(perms)) and set(perms) in
                ({"android.permission.INTERNET"}, {"android.permission.INTERNET", signature_permission}))
        print("QA_BADGING=passed", flush=True)

        stage = "pinned apksigner"
        signed = run(TOOLS / "apksigner", "verify", "--verbose", "--print-certs", apk)
        require("Verifies" in signed.splitlines() and "Number of signers: 1" in signed.splitlines() and
                "Verified using v2 scheme (APK Signature Scheme v2): true" in signed.splitlines())
        require([line for line in signed.splitlines() if line.startswith("Signer #1 certificate DN: ")] in
                (["Signer #1 certificate DN: CN=Android Debug, O=Android, C=US"],
                 ["Signer #1 certificate DN: C=US, O=Android, CN=Android Debug"]))
        print("QA_SIGNATURE=passed", flush=True)

        stage = "merged manifest"
        manifest = xml(run(ANALYZER, "manifest", "print", apk))
        require(manifest.tag == "manifest" and manifest.get("package") == package and
                a(manifest, "sharedUserId") is None and not manifest.findall("instrumentation") and
                not manifest.findall("queries"))
        all_requested = [child for child in manifest if child.tag.startswith("uses-permission")]
        require(all(child.tag == "uses-permission" and set(child.attrib) == {ANDROID + "name"}
                    for child in all_requested))
        declared = [a(child, "name") for child in all_requested]
        require(len(declared) == len(set(declared)) and set(declared) == set(perms))
        custom = manifest.findall("permission")
        if signature_permission in perms:
            require(len(custom) == 1 and a(custom[0], "name") == signature_permission and
                    a(custom[0], "protectionLevel") in ("signature", "0x00000002", "0x2", "2") and
                    set(custom[0].attrib) == {ANDROID + "name", ANDROID + "protectionLevel"})
        else:
            require(not custom)
        require(not manifest.findall("permission-group") and not manifest.findall("permission-tree"))
        applications = manifest.findall("application")
        require(len(applications) == 1)
        app = applications[0]
        require(a(app, "label") == LABEL and a(app, "debuggable") == "true" and
                a(app, "allowBackup") == "false" and a(app, "fullBackupContent") == "false" and
                a(app, "usesCleartextTraffic") == "false" and a(app, "networkSecurityConfig") is None and
                a(app, "permission") is None and a(app, "name") in (None, "android.app.Application"))
        rule_ref = a(app, "dataExtractionRules")
        require(isinstance(rule_ref, str))
        if rule_ref not in ("@xml/data_extraction_rules", "@" + package + ":xml/data_extraction_rules"):
            # Binary resource IDs are acceptable only if the pinned resource
            # dumper maps exactly that ID to the one expected XML resource.
            match = re.fullmatch(r"@(?P<id>0x[0-9a-fA-F]{8})", rule_ref)
            require(match)
            resource_id = match["id"].lower()
            resources = run(TOOLS / "aapt2", "dump", "resources", apk)
            records = [line.strip() for line in resources.splitlines()
                       if re.match(r"^\s*resource " + re.escape(resource_id) + r"\b", line)]
            require(len(records) == 1 and re.fullmatch(
                r"resource " + re.escape(resource_id) + r" (?:" + re.escape(package) +
                r":)?xml/data_extraction_rules(?:\s+.*)?", records[0]))
        acts = app.findall("activity")
        require(len(acts) == 1 and a(acts[0], "name") in (activity, ".MainActivity") and
                a(acts[0], "exported") == "true" and a(acts[0], "permission") is None)
        filters = acts[0].findall("intent-filter")
        require(len(filters) == 1 and len(filters[0]) == 2 and
                [a(x, "name") for x in filters[0].findall("action")] == ["android.intent.action.MAIN"] and
                [a(x, "name") for x in filters[0].findall("category")] == ["android.intent.category.LAUNCHER"])
        require(not any(app.findall(tag) for tag in ("activity-alias", "service", "receiver")))
        providers = app.findall("provider")
        if providers:
            require(len(providers) == 1)
            provider = providers[0]
            require(a(provider, "name") == "androidx.startup.InitializationProvider" and
                    a(provider, "authorities") == package + ".androidx-startup" and
                    a(provider, "exported") == "false" and a(provider, "grantUriPermissions") in (None, "false") and
                    not any(provider.findall(tag) for tag in ("grant-uri-permission", "path-permission", "intent-filter")) and
                    all(child.tag == "meta-data" for child in provider))
        print("QA_MANIFEST=passed", flush=True)

        stage = "compiled backup exclusions"
        with zipfile.ZipFile(apk) as archive:
            names = archive.namelist()
            require(len(names) == len(set(names)) and names.count("AndroidManifest.xml") == 1 and
                    names.count(RULES) == 1 and
                    not any(name.startswith("res/xml") and name.endswith("/data_extraction_rules.xml") and name != RULES
                            for name in names))
        rules = xml(run(ANALYZER, "resources", "xml", "--file", "/" + RULES, apk))
        require(rules.tag == "data-extraction-rules" and not rules.attrib and
                [child.tag for child in rules] == ["cloud-backup", "device-transfer"])
        for section in rules:
            require(not section.attrib and len(section) == len(DOMAINS) and
                    all(child.tag == "exclude" and child.attrib.get("path") == "." and
                        set(child.attrib) == {"domain", "path"} and not len(child) for child in section) and
                    {child.attrib["domain"] for child in section} == DOMAINS)
        print("QA_BACKUP=passed", flush=True)

        stage = "APK digest"
        with apk.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        require(re.fullmatch(r"[0-9a-f]{64}", digest))
        print("QA_PACKAGE=" + package, flush=True)
        print("QA_APK_SHA256=" + digest, flush=True)
        print("QA_PERMISSION_COUNT=" + str(len(perms)), flush=True)
        print("QA_LAUNCHER_COUNT=1", flush=True)
    except Exception:
        print("QA_INSPECTION_FAILED=" + stage, flush=True)
        return 1
    return 0


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(1)
    sys.exit(main(Path(sys.argv[1]), Path(sys.argv[2])))
