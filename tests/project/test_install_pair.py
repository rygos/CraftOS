"""Offline, synthetic inventory only. Exercise the real staged-copy CLI."""
import fcntl
import os
import shlex
import shutil
import subprocess
import sys
import unittest

if __package__:
    from .test_install_preflight import INSTALL, REVISION, InstallerFixture, candidate, free_port, sha
else:
    from test_install_preflight import INSTALL, REVISION, InstallerFixture, candidate, free_port, sha


SET = "01798351999000000000-1234567812344123a123123456789abc.cob"
SNAPSHOT = "1798352000.1234567"
INSTALLER = "b" * 40
ROLES = ("backend", "cache", "maintenance", "objects", "postgres", "scanner")


def private(path, data):
    path.write_bytes(data)
    path.chmod(0o600)
    return path


def encoded(lines):
    return ("\n".join(lines) + "\n").encode("ascii")


class PairFixture(InstallerFixture):
    def prepare_inventory(self, opts):
        self.media = self.root / "media copy"
        self.archive = self.root / "archive copy"
        self.records = self.root / "protected card"
        for folder in (self.media, self.archive, self.records):
            folder.mkdir(mode=0o700)
        self.backup = private(self.archive / SET, b"synthetic opaque backup bytes")
        self.card = self.records / "pair.v1"
        self.manifest = self.media / "release.manifest"
        self.files = {}
        for name in ("release.bundle", "installer.bundle", "provenance.bundle", "approval.bundle"):
            self.files[name] = private(self.media / name, f"inert fixture only: {name}".encode())
        self.metadata = [
            "manifest_format=craftos-candidate-media-v1", "repository=rygos/CraftOS",
            "platform=linux/amd64", f"release_version={REVISION}", f"installer_version={INSTALLER}",
            f"index_sha256={opts['expected-index-sha256']}",
            f"release_sha256={sha(self.files['release.bundle'].read_bytes())}",
            f"installer_sha256={sha(self.files['installer.bundle'].read_bytes())}",
        ]
        for role in ROLES:
            manifest = sha(f"synthetic manifest {role}".encode())
            image = sha(f"synthetic config {role}".encode())
            self.metadata.append(f"image.{role}=sha256:{manifest},sha256:{image}")
        self.fields = [
            "format=craftos-pair-inventory-v1", "profile=candidate-only",
            f"installation={opts['installation']}", "engine=podman", f"https_port={opts['https-port']}",
            f"backup_id={SET}", f"snapshot_unix={SNAPSHOT}", f"backup_sha256={sha(self.backup.read_bytes())}",
            f"provenance_sha256={sha(self.files['provenance.bundle'].read_bytes())}",
            f"approval_sha256={sha(self.files['approval.bundle'].read_bytes())}",
        ]
        self.pins = {
            "engine": "podman", "state-dir": self.state, "revision": REVISION,
            **{k: v for k, v in opts.items() if k != "index"},
            "installer-revision": INSTALLER, "backup": self.backup, "snapshot-unix": SNAPSHOT,
            "media-dir": self.media, "card": self.card,
        }
        self.write_fixture()

    def write_fixture(self, *, manifest=None, fields=None):
        # Simulate an operator holding a separate inventory. No production
        # trust, executable archives, personal data, live vault or credentials.
        body = encoded(self.metadata) if manifest is None else manifest
        private(self.manifest, body)
        lines = self.fields if fields is None else fields
        private(self.card, encoded([*lines, f"manifest_sha256={sha(body)}"]) + body)
        self.pins["expected-card-sha256"] = sha(self.card.read_bytes())

    def verify(self, *, script=INSTALL, env=None, extra=(), command="verify-pair", **changes):
        argv = [str(script), command]
        for key, value in {**self.pins, **changes}.items():
            if value is not None:
                argv += [f"--{key}", str(value)]
        result = subprocess.run(
            [*argv, *extra], cwd=self.root, env=env or self.env, capture_output=True,
            text=True, timeout=20, check=False,
        )
        self.assertEqual(self.log.read_bytes(), self.engine_log)
        for token in (str(self.root), SET, SNAPSHOT, "REMOTE_SENTINEL", "inert fixture",
                      self.pins["expected-card-sha256"]):
            self.assertNotIn(token, result.stdout + result.stderr)
        return result

    def rejected(self, **changes):
        result = self.verify(**changes)
        self.assertNotEqual(result.returncode, 0, result.stdout)
        self.assertEqual(result.stdout, "")
        self.assertTrue(result.stderr)

class PairInventoryTests(PairFixture):
    def setUp(self):
        super().setUp()
        opts = {**self.plan_options(), "https-port": free_port()}
        result = self.invoke(command="stage", **opts)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.engine_log = self.log.read_bytes()
        self.prepare_inventory(opts)

    def test_private_inventory_is_repeatable_without_source_or_engine(self):
        for directory in (self.backend, self.web, self.root / "candidate bundle"):
            shutil.rmtree(directory)
        (self.root / "candidate.index").unlink()
        script = self.root / "install.sh"
        shutil.copy2(INSTALL, script)
        # Only the same tools as verify-stage. No SDK, registry or archive reader.
        tools = self.root / "minimal"
        tools.mkdir(mode=0o700)
        for cmd in ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock"):
            (tools / cmd).symlink_to(shutil.which(cmd))
        before = self.snapshot()
        for _ in range(2):
            result = self.verify(script=script, env={**self.env, "PATH": str(tools)})
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("Inventar", result.stdout)
            self.assertIn("Keine Herkunftsprüfung", result.stdout)
            self.assertIn("keine Freigabe", result.stdout)
            self.assertNotIn("bestanden", result.stdout)
            self.assertEqual(before, self.snapshot())

    def test_separate_pins_and_complete_backup_identity_required(self):
        for field in ("installation", "https-port", "revision", "expected-index-sha256", "engine",
                      "state-dir", "backup", "snapshot-unix", "installer-revision",
                      "media-dir", "card", "expected-card-sha256"):
            with self.subTest(field=field):
                self.rejected(**{field: None})
        for field, value in (
            ("expected-card-sha256", "0" * 64), ("expected-index-sha256", "0" * 64),
            ("revision", "c" * 40), ("installer-revision", "d" * 40),
            ("snapshot-unix", "1798352000.1234568"), ("engine", "docker"),
            ("installation", "41c3f586-a2b0-4d9b-9d79-a77a42bb010c"), ("https-port", 1025),
        ):
            with self.subTest(field=field):
                self.rejected(**{field: value})
        self.rejected(extra=("--card", str(self.card)))
        self.rejected(extra=("--approve", "yes"))
        self.rejected(extra=("--web-dir", str(self.web)))
        self.rejected(command="verify-stage")

    def test_changed_bytes_or_missing_members_stop_without_repairs(self):
        members = [
            self.card, self.backup, self.manifest, *self.files.values(),
            self.state / "candidate" / "installation.v1",
            self.state / "candidate" / "backend" / self.backend_archive,
            self.state / "candidate" / "web" / self.web_archive,
        ]
        for path in members:
            with self.subTest(path=path.name):
                original = path.read_bytes()
                path.write_bytes(original[:-1] + bytes([original[-1] ^ 1]))
                before = self.snapshot()
                self.rejected()
                self.assertEqual(before, self.snapshot())
                path.unlink()
                self.rejected()
                self.assertFalse(path.exists())
                private(path, original)

    def test_different_copy_or_different_set_with_same_bytes_is_not_a_match(self):
        moved = self.backup.rename(self.archive / SET.replace("1234", "4321", 1))
        self.rejected(backup=moved)
        moved.rename(self.backup)
        release = self.files["release.bundle"]
        installer = self.files["installer.bundle"]
        release_data, installer_data = release.read_bytes(), installer.read_bytes()
        release.write_bytes(installer_data)
        installer.write_bytes(release_data)
        self.rejected()
        release.write_bytes(release_data)
        installer.write_bytes(installer_data)
        proof = self.files["provenance.bundle"]
        decision = self.files["approval.bundle"]
        proof_data = proof.read_bytes()
        proof.write_bytes(decision.read_bytes())
        decision.write_bytes(proof_data)
        self.rejected()

    def test_card_is_not_the_source_of_its_own_expected_identity(self):
        original = self.card.read_bytes()
        pin = self.pins["expected-card-sha256"]
        self.backup.write_bytes(b"an entirely different synthetic backup")
        self.write_fixture(fields=[
            f"backup_sha256={sha(self.backup.read_bytes())}" if line.startswith("backup_sha256=") else line
            for line in self.fields
        ])
        self.assertNotEqual(original, self.card.read_bytes())
        self.rejected(**{"expected-card-sha256": pin})
        self.rejected(**{"expected-card-sha256": self.pins["expected-card-sha256"].upper()})

    def test_even_repinned_record_needs_the_exact_schema_and_candidate_profile(self):
        original = self.card.read_bytes()
        for data in (
            original[:-1], original + b"\n", original.replace(b"\n", b"\r\n"),
            original + b"approved=true\n", original + b"\x00", original.replace(b"candidate-only", b"release"),
            original.replace(encoded([self.fields[5]]), b""), original.replace(encoded([self.fields[6]]), b""),
            original.replace(encoded([self.fields[8]]), b""), original.replace(encoded([self.fields[9]]), b""),
            original.replace(encoded([self.fields[5]]), encoded([self.fields[5]] * 2)),
            original.replace(encoded(self.fields[5:7]), encoded(self.fields[5:7][::-1])),
        ):
            with self.subTest(size=len(data)):
                self.card.write_bytes(data)
                self.rejected(**{"expected-card-sha256": sha(data)})

    def test_exact_media_inventory_required_even_when_supplied_files_agree(self):
        original = encoded(self.metadata)
        for data in (
            original.replace(b"linux/amd64", b"linux/arm64"), original.replace(b"rygos", b"other"),
            original.replace(REVISION.encode(), b"d" * 40),
            original.replace(INSTALLER.encode(), b"b" * 39), original[:-1],
            original.replace(b"image.cache", b"image.backend"),
            original.replace(b"image.cache", b"image.\x00cache"),
            original.replace(b"image.cache", b"image.unlisted"),
            original.replace(b"sha256:", b"latest:", 1), original.replace(b",sha256:", b":", 1),
            encoded(self.metadata[:-1]), encoded(self.metadata + [self.metadata[-1]]),
            encoded(self.metadata[:-2] + self.metadata[-2:][::-1]),
        ):
            with self.subTest(size=len(data)):
                self.write_fixture(manifest=data)
                self.rejected()

    def test_syntax_limits_for_timestamp_identifier_and_installer_revision(self):
        for stamp in ("0", "-1", "01", "1e9", "1.0000000001", "1.5\n", "1.5 ", "1.", "2;echo", "10111111111"):
            with self.subTest(timestamp=stamp):
                self.write_fixture(fields=[
                    f"snapshot_unix={stamp}" if line.startswith("snapshot_unix=") else line
                    for line in self.fields
                ])
                self.rejected(**{"snapshot-unix": stamp})
        self.write_fixture()
        for version in (INSTALLER.upper(), "latest", "1234", INSTALLER + "\r"):
            self.rejected(**{"installer-revision": version})
        for name in (SET.upper(), SET + ".ok", "latest", "pending"):
            path = self.backup.rename(self.archive / name)
            self.write_fixture(fields=[
                f"backup_id={name}" if line.startswith("backup_id=") else line for line in self.fields
            ])
            self.rejected(backup=path)
            path.rename(self.backup)

    def test_pending_unknown_or_busy_state_does_not_resume(self):
        for folder in (self.media, self.records, self.archive, self.state):
            with self.subTest(folder=folder.name):
                pending = private(folder / ".pending", b"other")
                self.rejected()
                self.assertEqual(pending.read_bytes(), b"other")
                pending.unlink()
        fd = os.open(self.state, os.O_RDONLY)
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            self.rejected()
        finally:
            os.close(fd)
        self.assertEqual(self.verify().returncode, 0)

    def test_wrong_modes_hardlinks_symlinks_and_nonregular_copies_stop(self):
        for folder in (self.media, self.records, self.archive):
            folder.chmod(0o750)
            self.rejected()
            folder.chmod(0o700)
        for path in (self.card, self.manifest, self.backup, self.files["installer.bundle"]):
            with self.subTest(path=path.name):
                path.chmod(0o640)
                self.rejected()
                path.chmod(0o600)
                second = self.root / "second"
                os.link(path, second)
                self.rejected()
                second.unlink()
                path.rename(second)
                path.symlink_to(second)
                self.rejected()
                path.unlink()
                os.mkfifo(path, 0o600)
                self.rejected()
                path.unlink()
                second.rename(path)
        alias = self.root / "alias"
        alias.symlink_to(self.records, target_is_directory=True)
        self.rejected(card=alias / "pair.v1")
        self.rejected(**{"media-dir": f"{self.media}/../{self.media.name}"})
        self.rejected(backup=self.backup.relative_to(self.root))
        self.rejected(card=self.card.relative_to(self.root))

    def test_sparse_or_empty_files_rejected_before_hashing_their_data(self):
        for path, cap in (
            (self.card, 8192), (self.manifest, 4096), (self.files["provenance.bundle"], 1048576),
            (self.files["approval.bundle"], 1048576), (self.files["release.bundle"], 8589934592),
            (self.files["installer.bundle"], 8589934592), (self.backup, 8589934592),
        ):
            with self.subTest(path=path.name):
                original = path.read_bytes()
                path.write_bytes(b"")
                self.rejected()
                with path.open("wb") as stream:
                    stream.truncate(cap + 1)
                self.rejected()
                path.write_bytes(original)

    def test_stable_inventory_and_stage_required_through_final_read(self):
        real = shlex.quote(shutil.which("sha256sum"))
        tool = self.bin / "sha256sum"
        for path in (self.card, self.files["release.bundle"], self.state / "candidate" / "installation.v1"):
            with self.subTest(path=path.name):
                original = path.read_bytes()
                tool.write_text(
                    "#!/bin/sh\nset -eu\n"
                    f"if [ /proc/self/fd/0 -ef {shlex.quote(str(self.backup))} ]; then\n"
                    f"  printf x >> {shlex.quote(str(path))}\nfi\nexec {real}\n",
                    encoding="utf-8",
                )
                tool.chmod(0o700)
                self.rejected()
                self.assertEqual(path.read_bytes(), original + b"x")
                path.write_bytes(original)


class ChangeCopiesTests(PairFixture):
    def setUp(self):
        super().setUp()
        # Inert transferred bytes only. No port, source checkout or engine at verification time.
        self.log.touch()
        self.engine_log = b""
        self.next_state = self.root / "second stage"
        self.next_state.mkdir(mode=0o700)
        self.next_revision = "c" * 40
        self.installation = "09f34ea9-9508-45e8-946f-f5ffbf8f6df5"
        first = self.copy(self.state, REVISION)
        self.prepare_inventory({"installation": self.installation, "https-port": 8443,
                                "expected-index-sha256": first})
        self.next_options = {"next-state-dir": self.next_state, "next-revision": self.next_revision,
                             "expected-next-index-sha256": self.copy(self.next_state, self.next_revision)}
        self.pins.update(self.next_options)

    def copy(self, state, revision):
        root = state / "candidate"
        root.mkdir(mode=0o700)
        for folder, kind, suffix in (("backend", "backend-linux-amd64", "oci.tar"), ("web", "web", "tar.gz")):
            target = root / folder
            target.mkdir(mode=0o700)
            candidate(target, kind, suffix, revision)
            for path in target.iterdir():
                path.chmod(0o600)
        index = subprocess.check_output([sys.executable, "-B", str(INSTALL.parent / "tools/installer_index.py"),
                                         "generate", "--root", str(root), "--revision", revision], timeout=5)
        private(root / "candidate.index", index)
        private(root / "installation.v1", encoded([
            "format=craftos-install-stage-v1", "profile=candidate-only", "platform=linux/amd64",
            f"installation={self.installation}", "engine=podman", "https_port=8443",
            f"revision={revision}", f"index_sha256={sha(index)}",
        ]))
        return sha(index)

    def test_offline_repeatable_and_original_pair_still_independent(self):
        script = self.root / "install.sh"
        shutil.copy2(INSTALL, script)
        tools = self.root / "minimal"
        tools.mkdir(mode=0o700)
        for cmd in ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock"):
            (tools / cmd).symlink_to(shutil.which(cmd))
        before = self.snapshot()
        for _ in range(2):
            result = self.verify(script=script, env={"PATH": str(tools)})
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("Kandidatenablage B", result.stdout)
            self.assertIn("kein Restore und kein Wechsel", result.stdout)
            self.assertEqual(before, self.snapshot())
        shutil.rmtree(self.next_state)
        self.rejected()
        self.assertEqual(self.verify(**dict.fromkeys(self.next_options)).returncode, 0)

    def test_requires_both_independent_sets_without_alias_or_fallback(self):
        for field in self.next_options:
            self.rejected(**{field: None})
        self.rejected(command="verify-stage", **dict.fromkeys((
            "installer-revision", "backup", "snapshot-unix", "media-dir", "card", "expected-card-sha256")))
        alias = self.root / "alias"
        alias.symlink_to(self.next_state, target_is_directory=True)
        for field, value in (("next-state-dir", alias), ("next-state-dir", self.state),
                             ("next-revision", REVISION), ("next-revision", "d" * 40),
                             ("expected-next-index-sha256", self.pins["expected-index-sha256"]),
                             ("expected-next-index-sha256", "d" * 64)):
            with self.subTest(field=field):
                self.rejected(**{field: value})
        self.rejected(extra=("--next-revision", self.next_revision))
        self.rejected(**{"state-dir": self.next_state, "next-state-dir": self.state})

    def test_both_bindings_and_backup_bytes_are_checked(self):
        root = self.next_state / "candidate"
        binding = root / "installation.v1"
        original = binding.read_bytes()
        for part in (self.installation, "podman", "8443"):
            binding.write_bytes(original.replace(part.encode(), b"other"))
            self.rejected()
        binding.write_bytes(original)
        for path in (root / "web" / f"craftos-web-{self.next_revision}.tar.gz", self.backup,
                     self.state / "candidate" / "installation.v1", self.card):
            data = path.read_bytes()
            path.write_bytes(data + b"x")
            before = self.snapshot()
            self.rejected()
            self.assertEqual(self.snapshot(), before)
            path.write_bytes(data)
        private(self.next_state / ".pending", b"unfinished")
        self.rejected()

    def test_busy_either_side_and_change_in_b_while_reading_a_stop(self):
        for state in (self.state, self.next_state):
            fd = os.open(state, os.O_RDONLY)
            try:
                fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
                self.rejected()
            finally:
                os.close(fd)
        binding = self.next_state / "candidate" / "installation.v1"
        tool = self.bin / "sha256sum"
        tool.write_text(
            "#!/bin/sh\nset -eu\n"
            f"if [ /proc/self/fd/0 -ef {shlex.quote(str(self.backup))} ]; then\n"
            f"  for dir in {shlex.quote(str(self.state))} {shlex.quote(str(self.next_state))}; do\n"
            '    if flock -n -E 93 "$dir" true; then exit 1; else [ "$?" -eq 93 ]; fi\n'
            "  done\n"
            f"  printf x >> {shlex.quote(str(binding))}\nfi\nexec {shlex.quote(shutil.which('sha256sum'))}\n")
        tool.chmod(0o700)
        self.rejected()
        self.assertTrue(binding.read_bytes().endswith(b"x"))


if __name__ == "__main__":
    unittest.main()
