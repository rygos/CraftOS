"""Private failure diagnostic for one unmodified synthetic image scan.
Print only fixed stage flags and bounded public advisory/catalog package IDs.
Never change scan return status or inspect secret findings.
"""
import json
import os
from pathlib import Path
import re
import stat
import sys

MAX_REPORT = 32 * 1024 * 1024
MAX_LOG = 1024 * 1024
LIMIT = 16


def read_fixed(path, maximum):
    try:
        fd = os.open(path, os.O_RDONLY | os.O_NONBLOCK | os.O_NOFOLLOW)
        with os.fdopen(fd, "rb") as stream:
            info = os.fstat(stream.fileno())
            if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1
                    or info.st_uid != os.geteuid() or not 0 < info.st_size <= maximum):
                return None
            value = stream.read(maximum + 1)
            return value if len(value) == info.st_size else None
    except OSError:
        return None


def json_report(path):
    value = read_fixed(path, MAX_REPORT)
    if value is None:
        return None
    try:
        result = json.loads(value)
        return result if isinstance(result, dict) else None
    except (ValueError, UnicodeError):
        return None


def public_findings(report):
    results = report.get("Results", []) if isinstance(report, dict) else []
    if not isinstance(results, list):
        return set(), set()
    catalogs = set()
    output = set()
    for result in results:
        if not isinstance(result, dict):
            continue
        kind = result.get("Type")
        if kind not in ("ubuntu", "dotnet-core"):
            continue
        packages = result.get("Packages") or []
        if not isinstance(packages, list):
            continue
        catalog = {item["Name"] for item in packages if isinstance(item, dict) and isinstance(item.get("Name"), str)}
        if catalog:
            catalogs.add(kind)
        findings = result.get("Vulnerabilities") or []
        if not isinstance(findings, list):
            continue
        for item in findings:
            if not isinstance(item, dict) or item.get("Severity") not in ("HIGH", "CRITICAL"):
                continue
            advisory, name = item.get("VulnerabilityID"), item.get("PkgName")
            if not isinstance(advisory, str) or not re.fullmatch(
                    r"(?:CVE-[0-9]{4}-[0-9]{4,8}|GHSA-[23456789cfghjmpqrvwx]{4}-[23456789cfghjmpqrvwx]{4}-[23456789cfghjmpqrvwx]{4}|USN-[0-9]{1,7}-[0-9]{1,3})", advisory):
                continue
            # Restrict to exact catalog-matched public distro/package grammar;
            # never emit paths, versions, target/image names, URLs or evidence.
            if not isinstance(name, str) or name not in catalog:
                output.add((kind, advisory, ""))
                continue
            if kind == "ubuntu":
                valid = re.fullmatch(r"[a-z0-9][a-z0-9+.-]{0,79}", name)
            else:
                valid = re.fullmatch(r"(?:Microsoft|System)\.[A-Za-z0-9._-]{1,79}", name)
            output.add((kind, advisory, name if valid else ""))
    return catalogs, output


def self_check():
    report = {"Results": [
        {"Type": "ubuntu", "Packages": [{"Name": "libssl3t64"}],
         "Vulnerabilities": [
             {"Severity": "HIGH", "VulnerabilityID": "CVE-2026-12345", "PkgName": "libssl3t64"},
             {"Severity": "CRITICAL", "VulnerabilityID": "CVE-2026-12346", "PkgName": "/private/path"},
             {"Severity": "LOW", "VulnerabilityID": "CVE-2026-12347", "PkgName": "libssl3t64"},
             {"Severity": "HIGH", "VulnerabilityID": "untrusted arbitrary string", "PkgName": "libssl3t64"}]},
        {"Type": "dotnet-core", "Packages": [{"Name": "Microsoft.NETCore.App"}],
         "Vulnerabilities": [{"Severity": "HIGH", "VulnerabilityID": "CVE-2026-12348", "PkgName": "Microsoft.NETCore.App"}]},
        {"Type": "unknown", "Packages": [{"Name": "not-public"}],
         "Vulnerabilities": [{"Severity": "HIGH", "VulnerabilityID": "CVE-2026-12349", "PkgName": "not-public"}]}]}
    catalogs, findings = public_findings(report)
    if catalogs != {"ubuntu", "dotnet-core"} or findings != {
            ("ubuntu", "CVE-2026-12345", "libssl3t64"),
            ("ubuntu", "CVE-2026-12346", ""),
            ("dotnet-core", "CVE-2026-12348", "Microsoft.NETCore.App")}:
        return 1
    print("PASS bounded scan diagnostic fixture")
    return 0


def main():
    if sys.argv[1:] == ["--self-test"]:
        return self_check()
    scratch = Path(sys.argv[1]) if len(sys.argv) == 2 else None
    if scratch is None or not scratch.is_absolute() or scratch.is_symlink():
        return 1
    try:
        info = scratch.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != os.geteuid() or stat.S_IMODE(info.st_mode) != 0o700:
            return 1
    except OSError:
        return 1
    log = read_fixed(scratch / "own-backend-security-scan.log", MAX_LOG) or b""
    report_dir = scratch / "reports"
    if report_dir.is_symlink():
        return 1
    report = json_report(report_dir / "backend.scan.json")
    cdx = json_report(report_dir / "backend.cdx.json")
    version = json_report(report_dir / "trivy-version.json")
    checksum = read_fixed(report_dir / "backend-image.sha256", 4096)
    catalogs, findings = public_findings(report)
    secret_failed = b"Secret scan found a match or failed; inspect privately." in log.splitlines()
    gate_inventory = any(b"missing package inventory: ubuntu" in line or b"missing package inventory: dotnet-core" in line
                         for line in log.splitlines())
    gate_severe = any(line.startswith(b"HIGH/CRITICAL findings: ") for line in log.splitlines())
    # Reached evidence is only inferred from exact artifacts and fixed
    # script markers; do not claim a successful stage from file presence.
    if gate_inventory or gate_severe:
        stage = "inventory-or-severity-gate"
    elif secret_failed:
        stage = "secret-scan-failed-or-error"
    elif checksum is not None:
        stage = "after-digest-unclassified"
    elif version is not None:
        stage = "digest-or-version"
    elif cdx is not None:
        stage = "version-or-conversion"
    elif report is not None:
        stage = "conversion-or-report"
    else:
        stage = "extract-or-report-unclassified"
    print("DIAG scan stage " + stage)
    print("DIAG scan artifacts "
          f"report={int(report is not None)} cdx={int(cdx is not None)} version={int(version is not None)} "
          f"digest={int(checksum is not None)} ubuntu={int('ubuntu' in catalogs)} dotnet={int('dotnet-core' in catalogs)} "
          f"secret-failed={int(secret_failed)} inventory-gate={int(gate_inventory)} severe-gate={int(gate_severe)}")
    selected = sorted(findings)[:LIMIT]
    for kind, advisory, name in selected:
        if name:
            print(f"DIAG public severe {kind} {advisory} {name}")
        else:
            print(f"DIAG public severe advisory {kind} {advisory}")
    if len(findings) > LIMIT:
        print("DIAG public severe output bounded")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, TypeError, UnicodeError):
        print("DIAG scan diagnostic unavailable")
        sys.exit(1)
