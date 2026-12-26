#!/usr/bin/env python3
"""Bounded QA-only phase observations. Does not access an engine or fixtures."""
from contextlib import contextmanager
import os
import stat
import sys
import tempfile
import unittest
from pathlib import Path

ROLES = ("BRIDGE", "DATA", "KEYS", "PG_SECRETS", "PG_INIT", "HOST_SECRETS",
         "MIGRATOR_SECRETS", "WRONG_CA_SECRETS")
PHASES = frozenset((
    "ROOT_GUARDS", "OCI_CHECK", "PROJECTION_BUILD", "PROJECTION_CHECK",
    "DOCKER_IDENTITY", "DOCKER_LOAD", "BACKEND_IDENTITY", "PG_REFERENCE",
    "PG_NUMERIC_ID", "SOURCE_INIT", "SOURCE_PG_START", "SOURCE_EMPTY_CATALOG",
    "WRONG_CA", "MIGRATE_FIRST", "MIGRATE_REPEAT", "HOST_FIRST", "SOURCE_STOP",
    "KEY_FIRST", "PG_RECREATE", "HOST_RESTART", "KEY_RESTART", "BACKUP",
    "TARGET_INIT", "TARGET_PG_START", "TARGET_EMPTY_CATALOG", "RESTORE",
    "TARGET_HOST", "FINAL_EQUALITY",
    *(phase + "_PRIVATE_" + check for phase in ("HOST_FIRST", "HOST_RESTART", "TARGET_HOST")
      for check in ("TARGET", "READY", "INFO", "RUNTIME")),
    *(site + "_" + role for site in ("SOURCE", "TARGET") for role in ROLES),
))
CLEANUP = frozenset(("PROBE_CONTAINER", "SEED_CONTAINER", "ONE_SHOT_CONTAINER",
                     "SOURCE_RESOURCES", "TARGET_RESOURCES", "EXACT_IMAGE", "TEMP_DIRECTORY"))
MILESTONES = (
    "Genuine own OCI candidate and exact local backend image identity verified.",
    "Exact Podman legacy metadata and physical layer hashes verified; link-free Docker projection prepared.",
    "Exact own OCI-to-Docker derivative loaded on existing non-rootless local Docker daemon.",
    "Actual verified PostgreSQL TLS, wrong CA denial, repeat migration and direct HTTPS readiness passed.",
    "Actual same-volume PostgreSQL/Host recreation and identity keyring equality passed.",
    "Actual DB-only pg_dump/pg_restore into separate isolated target, equality and HTTPS readiness passed; not encrypted full recovery.",
    "Run-owned synthetic lifecycle cleanup passed. No admin, installation or production approval.",
    "Exact Docker synthetic resource and candidate cleanup passed.",
)
NOTICES = frozenset((
    "Pinned PostgreSQL digest under nonaccepted name: yes",
    "Pinned PostgreSQL digest under nonaccepted name: no",
    "No unidentified Docker image removed.",
))


class Diagnostic:
    def __init__(self):
        self.current = "ROOT_GUARDS"
        self.primary = None
        self.cleanup_failure = None
        self.cleanup_attempted = False

    @contextmanager
    def phase(self, phase):
        if phase not in PHASES:
            raise ValueError("invalid fixed phase")
        prior, self.current = self.current, phase
        try:
            yield
        except BaseException:
            # At the inner operation, before unwinding through any cleanup.
            # A cleanup-only exception must not be relabeled as primary.
            if self.primary is None and self.cleanup_failure is None:
                self.primary = phase
            raise
        finally:
            self.current = prior

    @contextmanager
    def cleanup(self, phase):
        if phase not in CLEANUP:
            raise ValueError("invalid fixed cleanup phase")
        self.cleanup_attempted = True
        try:
            yield
        except BaseException:
            if self.cleanup_failure is None:
                self.cleanup_failure = phase
            raise

    def refuse_cleanup(self, phase):
        if phase not in CLEANUP:
            raise ValueError("invalid fixed cleanup phase")
        self.cleanup_attempted = True
        if self.cleanup_failure is None:
            self.cleanup_failure = phase

    def lines(self):
        outcome = self.cleanup_failure or ("COMPLETE" if self.cleanup_attempted else "NOT_STARTED")
        return ("Docker diagnostic primary: " + (self.primary or "NONE"),
                "Docker diagnostic cleanup: " + outcome)

    @property
    def passed(self):
        return self.primary is None and self.cleanup_failure is None and self.cleanup_attempted


def evaluate(lines, status):
    """Output only fixed approved milestones/enums even on malformed evidence."""
    primary_values = {"Docker diagnostic primary: " + x for x in PHASES | {"NONE"}}
    cleanup_values = {"Docker diagnostic cleanup: " + x for x in CLEANUP | {"COMPLETE", "NOT_STARTED"}}
    primary = [line for line in lines if line in primary_values]
    cleanup = [line for line in lines if line in cleanup_values]
    milestones = [line for line in lines if line in MILESTONES]
    notices = [line for line in lines if line in NOTICES]
    safe = list(milestones) if tuple(milestones) == MILESTONES[:len(milestones)] else []
    # The primary and cleanup observations remain independently visible
    # even if an unrecognized line makes the report as a whole invalid.
    safe += primary if len(primary) == 1 else []
    safe += cleanup if len(cleanup) == 1 else []
    safe += notices if len(notices) == len(set(notices)) else []
    valid = (len(primary) == len(cleanup) == 1 and len(safe) == len(lines)
             and tuple(milestones) == MILESTONES[:len(milestones)]
             and tuple(lines[-2:]) == (primary[0], cleanup[0]))
    success = (valid and status == 0 and tuple(milestones) == MILESTONES
               and not notices and primary[0].endswith(": NONE")
               and cleanup[0].endswith(": COMPLETE"))
    return success, valid, safe


def read_private(path):
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
    with os.fdopen(fd, "rb") as stream:
        before = os.fstat(stream.fileno())
        if not (stat.S_ISREG(before.st_mode) and before.st_uid == os.geteuid()
                and before.st_nlink == 1 and stat.S_IMODE(before.st_mode) == 0o600
                and 0 < before.st_size <= 65536):
            raise ValueError()
        raw = stream.read(65537)
        after = os.fstat(stream.fileno())
        if (len(raw) != before.st_size or
                (before.st_dev, before.st_ino, before.st_size, before.st_mode,
                 before.st_uid, before.st_nlink, before.st_mtime_ns, before.st_ctime_ns) !=
                (after.st_dev, after.st_ino, after.st_size, after.st_mode,
                 after.st_uid, after.st_nlink, after.st_mtime_ns, after.st_ctime_ns)):
            raise ValueError()
    if not raw.endswith(b"\n") or b"\r" in raw or b"\x00" in raw:
        raise ValueError()
    return raw.decode("utf-8").splitlines()


class DiagnosticsTests(unittest.TestCase):
    def test_failed_create_before_cleanup(self):
        d = Diagnostic()
        with self.assertRaises(RuntimeError):
            with d.phase("SOURCE_BRIDGE"):
                raise RuntimeError("PRIVATE-FIXTURE")
        self.assertEqual(d.lines(), ("Docker diagnostic primary: SOURCE_BRIDGE",
                                     "Docker diagnostic cleanup: NOT_STARTED"))
        self.assertFalse(d.passed)

    def test_private_report_file_modes_links_and_truncated_bytes(self):
        with tempfile.TemporaryDirectory(prefix="docker-diag-fixture-") as directory:
            path = Path(directory) / "report"
            path.write_bytes(b"fixed-fixture\n")
            path.chmod(0o600)
            self.assertEqual(read_private(path), ["fixed-fixture"])
            path.chmod(0o644)
            with self.assertRaises(ValueError):
                read_private(path)
            path.chmod(0o600)
            alias = Path(directory) / "alias"
            alias.symlink_to(path)
            with self.assertRaises(OSError):
                read_private(alias)
            alias.unlink()
            os.link(path, alias)
            with self.assertRaises(ValueError):
                read_private(path)
            alias.unlink()
            path.write_bytes(b"fixed-fixture")
            with self.assertRaises(ValueError):
                read_private(path)

    def test_primary_before_cleanup(self):
        d = Diagnostic()
        with self.assertRaises(RuntimeError):
            try:
                with d.phase("SOURCE_KEYS"):
                    raise RuntimeError("PRIVATE-FIXTURE")
            finally:
                with d.cleanup("SOURCE_RESOURCES"):
                    pass
        self.assertEqual(d.lines(), ("Docker diagnostic primary: SOURCE_KEYS",
                                     "Docker diagnostic cleanup: COMPLETE"))
        self.assertFalse(d.passed)

    def test_cleanup_only_not_primary(self):
        d = Diagnostic()
        with self.assertRaises(RuntimeError):
            with d.phase("SOURCE_KEYS"):
                with d.cleanup("SEED_CONTAINER"):
                    raise RuntimeError("PRIVATE-FIXTURE")
        self.assertEqual(d.lines(), ("Docker diagnostic primary: NONE",
                                     "Docker diagnostic cleanup: SEED_CONTAINER"))
        self.assertFalse(d.passed)

    def test_both_fail_first_primary_retained(self):
        d = Diagnostic()
        with self.assertRaises(RuntimeError):
            with d.phase("SOURCE_INIT"):
                try:
                    with d.phase("SOURCE_HOST_SECRETS"):
                        raise ValueError("PRIVATE-FIXTURE")
                finally:
                    with d.cleanup("SOURCE_RESOURCES"):
                        raise RuntimeError("PRIVATE-FIXTURE")
        self.assertEqual(d.lines(), ("Docker diagnostic primary: SOURCE_HOST_SECRETS",
                                     "Docker diagnostic cleanup: SOURCE_RESOURCES"))

    def test_interruption_and_refusal(self):
        d = Diagnostic()
        with self.assertRaises(KeyboardInterrupt):
            with d.phase("DOCKER_LOAD"):
                raise KeyboardInterrupt()
        d.refuse_cleanup("EXACT_IMAGE")
        self.assertFalse(d.passed)
        self.assertEqual(d.lines(), ("Docker diagnostic primary: DOCKER_LOAD",
                                     "Docker diagnostic cleanup: EXACT_IMAGE"))

    def test_report_success_exact_order_and_exit(self):
        d = Diagnostic()
        with d.cleanup("EXACT_IMAGE"):
            pass
        report = [*MILESTONES, *d.lines()]
        self.assertTrue(evaluate(report, 0)[0])
        self.assertFalse(evaluate(report, 1)[0])
        self.assertFalse(evaluate([*reversed(MILESTONES), *d.lines()], 0)[0])
        self.assertFalse(evaluate([*MILESTONES[:-1], *d.lines()], 0)[0])

    def test_report_unknown_and_duplicate_do_not_leak_or_pass(self):
        d = Diagnostic()
        with d.cleanup("EXACT_IMAGE"):
            pass
        for report in ([*MILESTONES, "PRIVATE-FIXTURE", *d.lines()],
                       [*MILESTONES, d.lines()[0], *d.lines()],
                       [*MILESTONES, d.lines()[0]]):
            success, valid, safe = evaluate(report, 0)
            self.assertFalse(success)
            self.assertFalse(valid)
            self.assertNotIn("PRIVATE-FIXTURE", safe)

    def test_failure_markers_independent_of_unknown_line(self):
        d = Diagnostic()
        with self.assertRaises(ValueError):
            with d.phase("SOURCE_DATA"):
                raise ValueError("PRIVATE-FIXTURE")
        d.refuse_cleanup("EXACT_IMAGE")
        success, valid, safe = evaluate([MILESTONES[0], "PRIVATE-FIXTURE", *d.lines()], 1)
        self.assertFalse(success)
        self.assertFalse(valid)
        self.assertTrue(set(d.lines()) <= set(safe))
        self.assertNotIn("PRIVATE-FIXTURE", safe)


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        unittest.main(argv=[sys.argv[0]], verbosity=2)
    elif len(sys.argv) == 4 and sys.argv[1] == "--report":
        try:
            status = int(sys.argv[3])
            success, valid, safe = evaluate(read_private(sys.argv[2]), status)
            for line in safe:
                print(line)
            if not valid:
                print("DB lifecycle evidence invalid or incomplete.", file=sys.stderr)
            if not success:
                print("DB lifecycle incomplete; no installation acceptance.", file=sys.stderr)
            sys.exit(0 if success else 1)
        except (OSError, ValueError, UnicodeError):
            print("DB lifecycle evidence invalid or incomplete.", file=sys.stderr)
            sys.exit(1)
    else:
        sys.exit(2)
