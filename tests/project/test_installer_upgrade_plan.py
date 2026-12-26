"""Synthetic, in-memory P19-14 operator review. No actual restore or upgrade."""
from dataclasses import asdict, replace
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from tools import installer_index, installer_upgrade_plan as plan

if __package__:
    from . import test_install_pair as pair, test_install_preflight as host
else:
    import test_install_pair as pair
    import test_install_preflight as host


def digest(data):
    return hashlib.sha256(data).hexdigest()


def wire(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode("ascii")


def checkpoint(change, steps, seen):
    return digest(wire({"format": "synthetic-upgrade-review-v1",
                        "change": asdict(change), "confirmed": steps,
                        "firstProcess": seen.first_probe_process, "currentProcess": seen.current_probe_process}))


INSTALLATION = "09f34ea9-9508-45e8-946f-f5ffbf8f6df5"
OPERATION = "379afe38-d93a-41e2-aa90-0a53ad686145"
OTHER = "538ffb69-f64d-473e-966f-22c3226229dc"
A = plan.Release("a" * 40, "b" * 40, digest(b"index A"), digest(b"manifest A"),
                 digest(b"release A"), digest(b"installer A"))
B = plan.Release("c" * 40, "d" * 40, digest(b"index B"), digest(b"manifest B"),
                 digest(b"release B"), digest(b"installer B"))
INVENTORY = plan.Inventory(INSTALLATION, "docker", "8443", A, B, digest(b"card"),
                           "01798351999000000000-1234567812344123a123123456789abc.cob",
                           "1798352000.123456789", digest(b"set"), digest(b"scope"))
BEFORE = plan.State(digest(b"journals A"), digest(b"database, objects, keys, receipts A"))
AFTER = plan.State(digest(b"journals B"), digest(b"database, objects, keys, receipts B"))
RESOURCES = digest(b"source storage")
ORIGINAL_PROOF = digest(b"synthetic archived comparison")
ISOLATED = digest(b"isolated storage")
VERIFIED_AT = "1798352400.123456789"
STEPS = ("isolated-restore", "old-runtime-stopped", "bootstrap", "migration",
         "unchanged-second-migration", "roles-rls", "tls-and-readiness", "business-probe", "restart")


def example(inventory=INVENTORY):
    # Simulate independent control records, not real recovery-tool output.
    report = wire({
        "format": "synthetic-isolated-full-comparison-v1", "result": "synthetic-match-only",
        "operation": OPERATION, "installation": inventory.installation,
        "manifest": inventory.source.manifest_sha256, "targetManifest": inventory.target.manifest_sha256,
        "resources": RESOURCES, "card": inventory.card_sha256,
        "set": inventory.backup_id, "snapshot": inventory.snapshot_unix,
        "sha256": inventory.backup_sha256, "scope": inventory.scope_sha256,
        "proof": ORIGINAL_PROOF, "verifiedAt": VERIFIED_AT, "isolatedTarget": ISOLATED,
        "restored": asdict(BEFORE),
    })
    change = plan.Change(OPERATION, inventory, RESOURCES, BEFORE, AFTER, digest(report))
    observed = plan.Observation(OPERATION, inventory, RESOURCES, BEFORE, ISOLATED,
                                ORIGINAL_PROOF, VERIFIED_AT, exclusive=True, writers_fenced=True,
                                ingress_closed=True, running_manifests=(inventory.source.manifest_sha256,),
                                pending=False)
    return change, observed, report


class UpgradeReviewTests(unittest.TestCase):
    def setUp(self):
        self.change, self.seen, self.report = example()

    def review(self, observed, steps=STEPS[:1], *, change=None, report=None, pin=None):
        change = self.change if change is None else change
        return plan.next_review(change, observed, confirmed=steps,
                                report=self.report if report is None else report,
                                expected_checkpoint_sha256=checkpoint(change, steps, observed) if pin is None else pin)

    def hold(self, *args, **kwargs):
        with self.assertRaises(plan.PlanError) as raised:
            self.review(*args, **kwargs)
        self.assertNotIn("PRIVATE_FIXTURE", str(raised.exception))

    def observation(self, count):
        running = (A.manifest_sha256,) if count == 1 else ()
        if count >= 7:
            running = (B.manifest_sha256,)
        first = digest(b"first isolated probe process") if count >= 7 else None
        return replace(self.seen, current=BEFORE if count < 4 else AFTER, running_manifests=running,
                       first_probe_process=first, current_probe_process=digest(b"restart") if count == 9 else first)

    def test_each_confirmed_boundary_only_returns_a_review_question(self):
        for count in range(1, len(STEPS) + 1):
            steps, observed = STEPS[:count], self.observation(count)
            expected = "review-" + STEPS[count] if count < len(STEPS) else "separate-operator-review"
            with self.subTest(last=steps[-1]):
                for _ in range(2):
                    self.assertEqual(self.review(observed, steps), expected)
                self.assertEqual(observed, self.observation(count))

    def test_unresolved_effect_or_lost_exclusivity_blocks_every_boundary(self):
        for count in range(1, len(STEPS) + 1):
            seen = self.observation(count)
            for field, value in (("pending", True), ("pending", None), ("exclusive", False),
                                 ("writers_fenced", False), ("ingress_closed", False),
                                 ("running_manifests", (A.manifest_sha256, B.manifest_sha256)),
                                 ("running_manifests", None)):
                with self.subTest(count=count, field=field):
                    self.hold(replace(seen, **{field: value}), STEPS[:count])
            self.hold(replace(seen, current=AFTER if count < 4 else BEFORE), STEPS[:count])

    def test_exact_running_release_must_agree_with_the_confirmed_phase(self):
        for count in (1, 3, 5, 7, 9):
            seen = self.observation(count)
            for running in ((), (A.manifest_sha256,), (B.manifest_sha256,), (digest(b"other"),)):
                if running != seen.running_manifests:
                    self.hold(replace(seen, running_manifests=running), STEPS[:count])

    def test_known_effect_without_confirmation_is_not_replayed(self):
        for previous in (1, 3, 6, 8):
            self.hold(self.observation(previous + 1), STEPS[:previous])
            self.hold(self.observation(previous), STEPS[:previous + 1])

    def test_unchanged_data_and_journals_do_not_imply_a_completed_migration(self):
        change = replace(self.change, after=BEFORE)
        before = self.observation(3)
        pin = checkpoint(change, STEPS[:3], before)
        self.assertEqual(self.review(before, STEPS[:3], change=change, pin=pin), "review-migration")
        self.hold(before, STEPS[:4], change=change, pin=pin)
        self.hold(replace(before, pending=True), STEPS[:3], change=change, pin=pin)

    def test_new_isolated_process_must_differ_and_match_current_record(self):
        seen = self.observation(9)
        self.hold(replace(seen, current_probe_process=None), STEPS)
        self.hold(replace(seen, current_probe_process=seen.first_probe_process), STEPS)
        self.hold(replace(seen, current_probe_process=digest(b"other")), STEPS,
                  pin=checkpoint(self.change, STEPS, seen))

    def test_old_or_transplanted_well_formed_checkpoint_is_refused(self):
        # The second run may have finished, although both journals look alike.
        self.hold(self.observation(4), STEPS[:4], pin=checkpoint(self.change, STEPS[:5], self.observation(5)))
        self.hold(self.observation(5), STEPS[:5], pin=checkpoint(self.change, STEPS[:4], self.observation(4)))
        for other in (replace(self.change, operation=OTHER),
                      replace(self.change, retained=replace(INVENTORY, target=replace(B, revision="7" * 40))),
                      replace(self.change, after=BEFORE), replace(self.change, resources_sha256=ISOLATED)):
            self.hold(self.seen, pin=checkpoint(other, STEPS[:1], self.seen))
        self.hold(self.seen, pin="")

    def test_missing_repeated_failed_reordered_or_extra_outcomes_even_if_repinned(self):
        self.hold(self.seen, ())
        for i, step in enumerate(STEPS):
            with self.subTest(step=step):
                self.hold(self.observation(9), STEPS[:i] + STEPS[i + 1:])
                self.hold(self.observation(9), STEPS[:i] + (step,) + STEPS[i:])
                self.hold(self.observation(9), STEPS[:i] + ("failed",) + STEPS[i + 1:])
        self.hold(self.observation(9), STEPS[::-1])
        self.hold(self.observation(9), STEPS + ("activate",))

    def test_fresh_inventory_must_match_both_releases_and_exact_backup(self):
        changes = ({"installation": OTHER}, {"engine": "podman"}, {"https_port": "9443"},
                   {"source": B, "target": A}, {"backup_id": INVENTORY.backup_id.replace("abc", "def")},
                   {"snapshot_unix": "1798352000.123456788"}, {"backup_sha256": digest(b"other")},
                   {"scope_sha256": digest(b"narrower")}, {"card_sha256": digest(b"old card")})
        for fields in changes:
            self.hold(replace(self.seen, retained=replace(INVENTORY, **fields)))
        for side, release in (("source", A), ("target", B)):
            for name in asdict(release):
                value = "9" * 40 if name.endswith("revision") else digest(b"other")
                swapped = replace(INVENTORY, **{side: replace(release, **{name: value})})
                self.hold(replace(self.seen, retained=swapped))

    def test_inconsistent_or_noncanonical_external_expectations_stop(self):
        for fields in ({"source": B}, {"target": replace(B, index_sha256=A.index_sha256)},
                       {"target": replace(B, manifest_sha256=A.manifest_sha256)},
                       {"target": replace(B, release_sha256=A.release_sha256)},
                       {"target": replace(B, installer_revision="latest")},
                       {"installation": OPERATION}, {"engine": "remote"}, {"https_port": "08443"},
                       {"backup_id": "latest"}, {"snapshot_unix": "1.1234567890"},
                       {"snapshot_unix": "1798352400.123456790"}, {"card_sha256": ""}):
            change, seen, report = example(replace(INVENTORY, **fields))
            self.hold(seen, change=change, report=report)

    def test_zero_pins_fail_even_when_the_synthetic_records_agree(self):
        zero = "0" * 64
        for side, release in (("source", A), ("target", B)):
            for field, value in asdict(release).items():
                with self.subTest(side=side, field=field):
                    invalid = replace(release, **{field: "0" * len(value)})
                    change, seen, report = example(replace(INVENTORY, **{side: invalid}))
                    self.hold(seen, change=change, report=report)
        for field in ("card_sha256", "backup_sha256", "scope_sha256"):
            change, seen, report = example(replace(INVENTORY, **{field: zero}))
            self.hold(seen, change=change, report=report)
        for field in ("resources_sha256", "restore_report_sha256"):
            with self.assertRaises(plan.PlanError):
                plan.validate(replace(self.change, **{field: zero}))
        for side, state in (("before", BEFORE), ("after", AFTER)):
            for field in ("journals_sha256", "data_sha256"):
                with self.assertRaises(plan.PlanError):
                    plan.validate(replace(self.change, **{side: replace(state, **{field: zero})}))
        for field in ("first_probe_process", "current_probe_process"):
            self.hold(replace(self.observation(9), **{field: zero}), STEPS)
        self.hold(self.seen, pin=zero)

    def test_missing_or_replaced_archived_proof_cannot_reuse_the_checkpoint(self):
        pin = checkpoint(self.change, STEPS[:1], self.seen)
        for field, key in (("archived_proof_sha256", "proof"), ("isolated_resources_sha256", "isolatedTarget")):
            for value in ("0" * 64, digest(b"replacement")):
                seen = replace(self.seen, **{field: value})
                report = wire(json.loads(self.report) | {key: value})
                change = replace(self.change, restore_report_sha256=digest(report))
                self.hold(seen, report=report, change=change, pin=pin)
                if value == "0" * 64:
                    self.hold(seen, report=report, change=change)

    def test_installer_revision_and_bytes_change_together_without_ordering_hashes(self):
        for target in (replace(B, installer_revision=A.installer_revision),
                       replace(B, installer_sha256=A.installer_sha256)):
            change, seen, report = example(replace(INVENTORY, target=target))
            self.hold(seen, change=change, report=report)
        unchanged = replace(B, installer_revision=A.installer_revision, installer_sha256=A.installer_sha256)
        lower_hex = replace(B, installer_revision="0" * 39 + "1", installer_sha256="0" * 63 + "1")
        for target in (unchanged, B, lower_hex):
            change, _, report = example(replace(INVENTORY, target=target))
            seen = replace(self.observation(9), retained=change.retained)
            self.assertEqual(self.review(seen, STEPS, change=change, report=report), "separate-operator-review")

    def test_identity_journal_and_data_must_survive_each_pause(self):
        for count in (1, 3, 4, 5, 9):
            seen = self.observation(count)
            for fields in ({"operation": OTHER}, {"resources_sha256": ISOLATED},
                           {"current": replace(seen.current, data_sha256=digest(b"foreign objects"))},
                           {"current": replace(seen.current, journals_sha256=digest(b"partial commit"))}):
                self.hold(replace(seen, **fields), STEPS[:count])

    def test_restore_proof_is_immutable_specific_and_separate(self):
        for report in (b"", b"PRIVATE_FIXTURE", self.report + b"\n", bytearray(self.report)):
            self.hold(self.seen, report=report)
        self.hold(replace(self.seen, archived_proof_sha256=digest(b"recreated ok")))
        self.hold(replace(self.seen, verified_unix="1798352400.123456788"))
        for fields in ({"result": "pending"}, {"result": "failed"}, {"format": "db-only"},
                       {"operation": OTHER}, {"installation": OTHER}, {"manifest": B.manifest_sha256},
                       {"targetManifest": A.manifest_sha256}, {"resources": ISOLATED},
                       {"set": "latest"}, {"scope": digest(b"partial")}, {"card": digest(b"other")},
                       {"snapshot": "1798352000.123456788"}, {"sha256": digest(b"other")},
                       {"restored": asdict(AFTER)}, {"allowStart": True}):
            report = wire(json.loads(self.report) | fields)
            self.hold(self.seen, report=report, change=replace(self.change, restore_report_sha256=digest(report)))
        report = wire(json.loads(self.report) | {"isolatedTarget": RESOURCES})
        self.hold(replace(self.seen, isolated_resources_sha256=RESOURCES), report=report,
                  change=replace(self.change, restore_report_sha256=digest(report)))


class StagedUpgradeTests(host.InstallerFixture):
    def test_existing_pair_and_second_stage_supply_disjoint_inputs(self):
        # The existing CLI uses only a read-only mock engine for staging.
        old = pair.PairInventoryTests()
        self.addCleanup(old.doCleanups)
        old.setUp()
        bundle = self.root / "new bundle"
        for directory, kind, suffix in (("backend", "backend-linux-amd64", "oci.tar"),
                                        ("web", "web", "tar.gz")):
            (bundle / directory).mkdir(mode=0o700, parents=True)
            host.candidate(bundle / directory, kind, suffix, B.revision)
        index = installer_index.make_index(str(bundle), B.revision)
        options = {"revision": B.revision, "installation": old.pins["installation"],
                   "https-port": old.pins["https-port"], "expected-index-sha256": digest(index)}
        result = self.invoke(command="stage", **options, **{
            "backend-dir": bundle / "backend", "web-dir": bundle / "web",
            "index": pair.private(self.root / "new.index", index),
        })
        self.assertEqual(result.returncode, 0, result.stderr)
        baseline = old.snapshot(), self.snapshot(), self.log.read_bytes()
        self.assertEqual(old.verify().returncode, 0)
        argv = [str(host.INSTALL), "verify-stage", "--engine", "podman", "--state-dir", str(self.state)]
        for name, value in options.items():
            argv.extend(("--" + name, str(value)))
        result = subprocess.run(argv, env=self.env, cwd=self.root, capture_output=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        source = plan.Release(host.REVISION, pair.INSTALLER, old.pins["expected-index-sha256"],
                              digest(old.manifest.read_bytes()), digest(old.files["release.bundle"].read_bytes()),
                              digest(old.files["installer.bundle"].read_bytes()))
        inventory = plan.Inventory(INSTALLATION, "podman", str(options["https-port"]), source,
                                   replace(B, index_sha256=digest(index)), old.pins["expected-card-sha256"],
                                   pair.SET, pair.SNAPSHOT, digest(old.backup.read_bytes()), INVENTORY.scope_sha256)
        change, seen, report = example(inventory)
        current = replace(inventory, card_sha256=digest(old.card.read_bytes()),
                          target=replace(B, index_sha256=digest((self.state / "candidate/candidate.index").read_bytes())))
        pin = checkpoint(change, STEPS[:1], seen)
        result = plan.next_review(change, replace(seen, retained=current), report=report,
                                  confirmed=STEPS[:1], expected_checkpoint_sha256=pin)
        self.assertEqual(result, "review-old-runtime-stopped")
        self.assertEqual(baseline, (old.snapshot(), self.snapshot(), self.log.read_bytes()))


if __name__ == "__main__":
    unittest.main()
