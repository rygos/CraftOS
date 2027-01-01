"""Exercise inert, installation-bound copies through the operator's Bash CLI."""
import fcntl
import os
from pathlib import Path
import shlex
import shutil
import subprocess
import unittest

if __package__:
    from .test_install_preflight import INSTALL, REVISION, InstallerFixture, free_port
else:
    from test_install_preflight import INSTALL, REVISION, InstallerFixture, free_port


class InstallerStageTests(InstallerFixture):
    def setUp(self):
        super().setUp()
        self.options = {**self.plan_options(), "https-port": free_port()}
        self.pins = {
            "engine": "podman", "state-dir": self.state, "revision": REVISION,
            **{k: v for k, v in self.options.items() if k != "index"},
        }
        self.staged = self.state / "candidate"

    def stage(self, **changes):
        return self.invoke(command="stage", **{**self.options, **changes})

    def verify(self, script=INSTALL, env=None, extra=(), **changes):
        argv = [str(script), "verify-stage"]
        for key, value in {**self.pins, **changes}.items():
            if value is not None:
                argv += [f"--{key}", str(value)]
        result = subprocess.run(
            argv + list(extra), cwd=self.root, env=self.env if env is None else env,
            capture_output=True, text=True, timeout=15, check=False,
        )
        if result.returncode:
            self.assertEqual(result.stdout, "")
        return result

    def tool(self, name, body):
        program = self.bin / name
        program.write_text("#!/bin/sh\nset -eu\n" + body + "\n", encoding="utf-8")
        program.chmod(0o700)

    def prepared(self):
        result = self.stage()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("Kandidatenkopie abgelegt und geprüft", result.stdout)
        self.assertIn("Keine Images geladen", result.stdout)
        self.assertIn("Keine Produktionsfreigabe", result.stdout)
        self.assertNotIn("REMOTE_SENTINEL", result.stdout + result.stderr)

    def assert_incomplete(self):
        self.assertFalse(self.staged.exists())
        dirs = list(self.state.iterdir())
        self.assertEqual(len(dirs), 1)
        self.assertTrue(dirs[0].name.startswith(".pending."))
        self.assertEqual(dirs[0].stat().st_mode & 0o7777, 0o700)
        before = self.snapshot()
        self.assert_refused(self.verify(), "Ablage fehlt")
        self.assert_refused(self.stage(), "leerem privatem Zustand")
        self.assertEqual(before, self.snapshot())

    def test_stages_only_exact_private_copies_and_non_executable_binding(self):
        self.prepared()
        self.assertEqual(list(self.state.iterdir()), [self.staged])
        members = {
            **{f"backend/{p.name}": p for p in self.backend.iterdir()},
            **{f"web/{p.name}": p for p in self.web.iterdir()},
            "candidate.index": self.options["index"],
        }
        self.assertEqual({str(p.relative_to(self.staged)) for p in self.staged.rglob("*")},
                         {*members, "installation.v1", "backend", "web"})
        for path in self.state.rglob("*"):
            self.assertFalse(path.is_symlink())
            self.assertEqual(path.stat().st_uid, os.geteuid())
            self.assertEqual(path.stat().st_mode & 0o7777, 0o700 if path.is_dir() else 0o600)
            if path.is_file():
                self.assertEqual(path.stat().st_nlink, 1)
        for relative, original in members.items():
            copy = self.staged / relative
            self.assertFalse(copy.samefile(original))
            self.assertEqual(copy.read_bytes(), original.read_bytes())
        self.assertEqual(
            (self.staged / "installation.v1").read_bytes(),
            ("format=craftos-install-stage-v1\nprofile=candidate-only\nplatform=linux/amd64\n"
             f"installation={self.pins['installation']}\nengine=podman\n"
             f"https_port={self.pins['https-port']}\nrevision={REVISION}\n"
             f"index_sha256={self.pins['expected-index-sha256']}\n").encode("ascii"),
        )
        calls = self.log.read_text().splitlines()
        self.assertEqual(len(calls), 4)
        self.assertEqual(calls[0], "--remote=false --version ")
        self.assertTrue(calls[2].startswith("--remote=false info --format "))
        self.assertFalse(Path(calls[1].removeprefix("profile=")).exists())

    def test_fresh_copy_verifies_without_original_download_sdk_engine_or_checkout(self):
        self.prepared()
        new = self.root / "isolated local copy"
        shutil.copytree(self.state, new)
        operator_cli = self.root / "install.sh"
        shutil.copy2(INSTALL, operator_cli)
        for old in (self.state, self.backend, self.web, self.options["index"],
                    self.root / "candidate bundle"):
            old.rename(old.with_suffix(".unavailable"))
        only = self.root / "tools"
        only.mkdir()
        for name in ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock"):
            (only / name).symlink_to(shutil.which(name))
        before = self.snapshot()
        for _ in range(2):
            result = self.verify(script=operator_cli, env={"PATH": str(only)}, **{"state-dir": new})
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("Keine Engine- oder Portprüfung", result.stdout)
            self.assertIn("Keine Signatur", result.stdout)
            self.assertEqual(result.stderr, "")
            self.assertEqual(result.stdout.splitlines(), [
                "Private Kandidatenkopie und Installationszuordnung stimmen. Keine Engine- oder Portprüfung.",
                f"Geprüfte Revision: {REVISION}",
                f"Vorgesehene Engine: {self.pins['engine']}",
                "Dienststatus und Sicherungsalter ungeprüft. Keine Startfreigabe.",
                "Keine Signatur, keine Installation, keine Restore- oder Produktionsfreigabe.",
            ])
        self.assertEqual(before, self.snapshot())

    def test_existing_private_state_is_never_replaced(self):
        self.prepared()
        before = self.snapshot()
        self.assert_refused(self.stage(), "leerem privatem Zustand")
        self.assert_refused(self.stage(installation="f" * 8 + "-0000-4000-8000-000000000000"),
                            "leerem privatem Zustand")
        self.assertEqual(before, self.snapshot())
        self.assertEqual(len(self.log.read_text().splitlines()), 4)

    def test_stage_needs_explicit_id_and_independently_matching_pin(self):
        for omit in ("index", "expected-index-sha256", "installation"):
            with self.subTest(omit=omit):
                args = {k: v for k, v in self.options.items() if k != omit}
                self.assert_refused(self.invoke(command="stage", **args),
                                    "UUIDv4" if omit == "installation" else "Indexoptionen")
        self.assert_refused(self.stage(**{"expected-index-sha256": "b" * 64}), "Digest")
        self.assert_before_engine()
        self.assertEqual(list(self.state.iterdir()), [])

    def test_reverification_needs_all_expectations_without_source_options(self):
        self.prepared()
        for key in self.pins:
            with self.subTest(key=key):
                self.assertNotEqual(self.verify(**{key: None}).returncode, 0)
        for key in ("backend-dir", "web-dir", "index", "min-free-mib"):
            with self.subTest(key=key):
                self.assert_refused(self.verify(extra=(f"--{key}", "ignored")), "erwartet nur")
        self.assert_refused(self.verify(extra=("--engine", "podman")), "Doppelte Option")
        self.assertEqual(len(self.log.read_text().splitlines()), 4)

    def test_stable_identity_does_not_accept_different_operator_expectations(self):
        self.prepared()
        for key, value in {
            "engine": "docker", "https-port": 1024,
            "installation": "b4a77ba6-9dea-481a-b228-d87b59a61609",
            "expected-index-sha256": "c" * 64,
        }.items():
            with self.subTest(key=key):
                self.assert_refused(self.verify(**{key: value}), "Installationszuordnung")
        self.assertNotEqual(self.verify(revision="b" * 40).returncode, 0)
        self.assertEqual(len(self.log.read_text().splitlines()), 4)

    def test_staged_bytes_and_receipt_are_rechecked_on_each_use(self):
        self.prepared()
        for path in self.staged.rglob("*"):
            if path.is_file():
                with self.subTest(file=path.name):
                    original = path.read_bytes()
                    path.write_bytes(b"x" + original[1:])
                    self.assertNotEqual(self.verify().returncode, 0)
                    path.write_bytes(original)
        marker = self.staged / "installation.v1"
        marker.write_bytes(marker.read_bytes().replace(b"candidate-only", b"released"))
        self.assert_refused(self.verify(), "Installationszuordnung")

    def test_extra_members_links_and_changed_modes_do_not_count_as_ready(self):
        self.prepared()
        for directory in (self.state, self.staged, self.staged / "web"):
            extra = directory / ".unrelated"
            extra.write_bytes(b"synthetic")
            self.assertNotEqual(self.verify().returncode, 0)
            self.assertEqual(extra.read_bytes(), b"synthetic")
            extra.unlink()
        for path in (self.state, self.staged, self.staged / "backend", self.staged / "installation.v1",
                     self.staged / "candidate.index", self.staged / "web" / self.web_archive):
            with self.subTest(name=path.name):
                old = path.stat().st_mode & 0o777
                path.chmod(old | 0o040)
                self.assertNotEqual(self.verify().returncode, 0)
                path.chmod(old)
        marker = self.staged / "installation.v1"
        outside = self.root / "outside"
        os.link(marker, outside)
        self.assertNotEqual(self.verify().returncode, 0)
        marker.unlink()
        marker.symlink_to(outside)
        self.assertNotEqual(self.verify().returncode, 0)

    def test_copy_budget_is_in_addition_to_operator_reserve_before_engine(self):
        self.tool("df", "printf 'Avail\\n1024\\n'")
        self.assert_refused(self.stage(), "Mindestfreiraum")
        self.assert_before_engine()
        self.assertEqual(list(self.state.iterdir()), [])

    def test_storage_shortfall_after_copy_cannot_publish(self):
        self.tool("df", 'if [ -e "' + str(self.log) + '" ]; then n=1023; else n=4096; fi\n'
                  'printf "Avail\\n%s\\n" "$n"')
        self.assert_refused(self.stage(), "Mindestfreiraum")
        self.assert_incomplete()

    def test_concurrent_operator_holds_real_directory_lock(self):
        fd = os.open(self.state, os.O_RDONLY | os.O_DIRECTORY)
        self.addCleanup(os.close, fd)
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        self.assert_refused(self.stage(), "belegt oder nicht sperrbar")
        self.assertEqual(list(self.state.iterdir()), [])
        fcntl.flock(fd, fcntl.LOCK_UN)
        self.prepared()
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        self.assert_refused(self.verify(), "belegt oder nicht sperrbar")

    def test_relative_command_search_path_refused_before_entering_private_state(self):
        self.env["PATH"] += ":."
        self.assert_refused(self.stage(), "absolute Suchpfade")
        self.assert_refused(self.verify(), "absolute Suchpfade")
        self.assert_before_engine()
        self.assertEqual(list(self.state.iterdir()), [])

    def test_capacity_exactly_reserve_plus_eight_rounded_small_files(self):
        self.tool("df", 'if [ -e "' + str(self.log) + '" ]; then n=1024; else n=1032; fi\n'
                  'printf "Avail\\n%s\\n" "$n"')
        self.prepared()

    def test_state_replaced_during_engine_probe_stays_empty(self):
        prior = self.root / "before"
        self.mutate_on_mock_info("mv -- " + shlex.quote(str(self.state)) + " " + shlex.quote(str(prior))
                                 + "; mkdir -m 700 -- " + shlex.quote(str(self.state)))
        self.assert_refused(self.stage(), "während der Prüfung geändert")
        self.assertEqual(list(self.state.iterdir()), [])
        self.assertEqual(list(prior.iterdir()), [])

    def test_copy_error_does_not_disclose_diagnostics_or_allow_partial_reuse(self):
        self.tool("dd", "echo REMOTE_SENTINEL >&2\nexit 1")
        self.assert_refused(self.stage(), "Paketkopie fehlgeschlagen")
        self.assert_incomplete()

    def test_reported_success_with_short_copy_requires_actual_rehash(self):
        # Simulate a benign incomplete file transfer, leaving its size nonzero.
        self.tool("dd", 'case "$1" in\n  if=*.oci.tar) printf x >"${2#of=}" ;;\n'
                  '  *) exec ' + shlex.quote(shutil.which("dd")) + ' "$@" ;;\nesac')
        self.assert_refused(self.stage(), "Prüfsumme")
        self.assert_incomplete()

    def test_changed_input_during_copy_keeps_only_pending_state(self):
        self.tool("dd", shlex.quote(shutil.which("dd")) + ' "$@"\n'
                  + 'case "$1" in if=*.oci.tar) printf x >>' + shlex.quote(str(self.options["index"]))
                  + ' ;; esac')
        self.assert_refused(self.stage(), "beim Kopieren verändert")
        self.assert_incomplete()

    def test_publication_never_clobbers_another_directory(self):
        self.tool("mv", "mkdir candidate\nprintf preserved >candidate/existing\nexec "
                  + shlex.quote(shutil.which("mv")) + ' "$@"')
        self.assert_refused(self.stage(), "nicht eindeutig übernommen")
        self.assertEqual((self.staged / "existing").read_bytes(), b"preserved")
        self.assertFalse((self.staged / "installation.v1").exists())
        self.assert_refused(self.verify(), "Ablage fehlt")

    def test_final_sync_error_never_reports_success_or_deletes_the_candidate(self):
        self.tool("sync", 'if [ "$2" = "." ]; then exit 1; fi\nexec '
                  + shlex.quote(shutil.which("sync")) + ' "$@"')
        result = self.stage()
        self.assert_refused(result, "Ablage nicht bestätigt")
        self.assertNotIn("Kandidatenkopie abgelegt", result.stdout)
        self.assertTrue((self.staged / "installation.v1").is_file())
        self.assert_refused(self.stage(), "leerem privatem Zustand")

    def test_sync_failure_is_not_a_successful_stage(self):
        self.tool("sync", "exit 1")
        self.assert_refused(self.stage(), "nicht bestätigt")
        self.assert_incomplete()


if __name__ == "__main__":
    unittest.main()
