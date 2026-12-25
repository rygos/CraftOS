#!/usr/bin/env python3
"""Runner-only inert source stage and exact existing unittest suite; no network."""
import base64
import hashlib
import json
import os
from pathlib import Path
import runpy
import stat
import subprocess
import sys
import unittest

QA = Path(__file__).resolve().parent
EXPECTED = {
    "test_exact_separate_app_and_public_defines",
    "test_wrong_pin_invalid_run_and_nonempty_destination",
    "test_ca_link_bad_mode_or_multiple_pems_rejected",
    "test_locked_source_mismatch_fails_before_stage",
    "test_normal_lab_sources_do_not_reference_qa_build",
}


def require(value):
    if not value:
        raise ValueError()


def test_source():
    # Exact original fixture; do not mock or replace the stage implementation.
    fixture = runpy.run_path(str(QA / "test_stage_app.py"))
    cls = fixture["StageTests"]
    suite = unittest.defaultTestLoader.loadTestsFromTestCase(cls)
    require(suite.countTestCases() == 5 and {t._testMethodName for t in suite} == EXPECTED)

    class Result(unittest.TestResult):
        def __init__(self):
            super().__init__()
            self.passed = []

        def addSuccess(self, test):
            super().addSuccess(test)
            self.passed.append(test._testMethodName)

    result = Result()
    suite.run(result)
    require(result.wasSuccessful() and result.testsRun == 5 and
            not result.skipped and not result.expectedFailures and not result.unexpectedSuccesses and
            len(result.passed) == 5 and set(result.passed) == EXPECTED)
    for name in sorted(EXPECTED):
        print(f"Python inert staging: {name}: passed")
    print("Five exact existing Python staging methods passed (no SDK, TLS, engine or socket).")


def private_root(raw):
    root = Path(raw)
    info = root.lstat()
    require(root.is_absolute() and root.resolve() == root and stat.S_ISDIR(info.st_mode) and
            info.st_uid == os.geteuid() and stat.S_IMODE(info.st_mode) == 0o700)
    return root


def prepare(raw):
    root = private_root(raw)
    # Use the exact intentionally invalid PEM-shaped fixture from the existing
    # source-stage test. It is not a CA and never used for certificate trust.
    fixture = runpy.run_path(str(QA / "test_stage_app.py"))
    ca, pin, run = fixture["CA"], fixture["PIN"], fixture["RUN"]
    require(isinstance(ca, bytes) and ca == b"-----BEGIN CERTIFICATE-----\nAQID\n-----END CERTIFICATE-----\n" and
            hashlib.sha256(ca).hexdigest() == pin and run == "1" * 32)
    destination, certificates = root / "stage", root / "inert-certificates"
    destination.mkdir(mode=0o700)
    certificates.mkdir(mode=0o700)
    run_dir = certificates / run
    run_dir.mkdir(mode=0o700)
    pem = run_dir / "ca.pem"
    with pem.open("xb") as file:
        os.fchmod(file.fileno(), 0o600)
        file.write(ca)
    # Actual source-stage CLI, identical checks. No change to its source pin,
    # no private key, no certificate generation/import, no SDK/engine access.
    result = subprocess.run([sys.executable, "-B", str(QA / "stage_app.py"),
                             "--private-parent", str(destination), "--ca-parent", str(certificates),
                             "--run", run, "--expected-ca-pin", pin], capture_output=True, timeout=30)
    require(result.returncode == 0 and result.stdout ==
            b"Isolated mobile QA app stage prepared; no build or connection.\n")
    app = destination / "app"
    defines = destination / "qa-defines.json"
    require(set(p.name for p in destination.iterdir()) == {"app", "qa-defines.json"} and
            app.is_dir() and not app.is_symlink() and
            len([p for p in app.rglob("*") if p.is_file()]) == 16 and
            not any(p.is_symlink() for p in app.rglob("*")))
    observed = json.loads(defines.read_text(encoding="ascii"))
    require(observed == {"CRAFTOS_QA_RUN": run, "CRAFTOS_QA_CA_PEM_B64": base64.b64encode(ca).decode("ascii"),
                         "CRAFTOS_QA_CA_SHA256": pin})
    require(not (app / "lib/auth").exists() and not (app / "lib/offline").exists())
    print("Exact independent shaped-PEM source stage prepared: 16 files, no real trust or connection.")


if __name__ == "__main__":
    try:
        require(__debug__ and os.geteuid() != 0)
        os.umask(0o077)
        if sys.argv[1:] == ["python"]:
            test_source()
        elif len(sys.argv) == 3 and sys.argv[1] == "stage":
            prepare(sys.argv[2])
        else:
            raise ValueError()
    except Exception:
        print("Private inert mobile QA preflight failed.", file=sys.stderr)
        sys.exit(1)
