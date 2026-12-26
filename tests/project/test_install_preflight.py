"""Synthetic, non-deploying checks for the first-install preflight."""
import hashlib
import os
from pathlib import Path
import platform
import shlex
import socket
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
INSTALL = ROOT / "install.sh"
REVISION = "a" * 40


def sha(data):
    return hashlib.sha256(data).hexdigest()


def candidate(directory, kind, suffix, revision=REVISION):
    archive = f"craftos-{kind}-{revision}.{suffix}"
    content = b"synthetic archive bytes; do not extract"
    info = f"version={revision}\ncommit={revision}\nartifact={archive}\n".encode()
    (directory / archive).write_bytes(content)
    (directory / "BUILD-INFO.txt").write_bytes(info)
    (directory / "SHA256SUMS").write_text(
        f"{sha(content)}  {archive}\n{sha(info)}  BUILD-INFO.txt\n",
        encoding="ascii",
    )
    return archive


def free_port():
    # The preflight itself does not bind or reserve a service port.
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
        listener.bind(("127.0.0.1", 0))
        return listener.getsockname()[1]


class HelpTests(unittest.TestCase):
    def test_only_preparation_commands_are_exposed(self):
        help_result = subprocess.run(
            [str(INSTALL), "--help"], capture_output=True, text=True, timeout=5,
            check=False,
        )
        self.assertEqual(help_result.returncode, 0)
        self.assertIn("check --engine", help_result.stdout)
        self.assertIn("plan --engine", help_result.stdout)
        self.assertIn("stage --engine", help_result.stdout)
        self.assertIn("verify-stage --engine", help_result.stdout)
        refused = subprocess.run(
            [str(INSTALL), "install"], capture_output=True, text=True, timeout=5,
            check=False,
        )
        self.assertNotEqual(refused.returncode, 0)


@unittest.skipUnless(
    platform.system() == "Linux" and platform.machine() == "x86_64" and os.geteuid() != 0,
    "The check deliberately supports only a non-root Linux x86_64 host.",
)
class InstallerFixture(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="craftos-installer-fixture-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.backend = self.root / "backend candidate"
        self.web = self.root / "web candidate"
        self.state = self.root / "persistent state"
        self.bin = self.root / "bin"
        for directory in (self.backend, self.web, self.state, self.bin):
            directory.mkdir(mode=0o700)
        self.backend_archive = candidate(self.backend, "backend-linux-amd64", "oci.tar")
        self.web_archive = candidate(self.web, "web", "tar.gz")
        self.log = self.root / "engine-observations"
        self.env = dict(os.environ)
        self.env.update({
            "PATH": f"{self.bin}:{os.environ['PATH']}",
            "DOCKER_HOST": "REMOTE_SENTINEL",
            "DOCKER_CONTEXT": "REMOTE_SENTINEL",
            "DOCKER_CONFIG": "REMOTE_SENTINEL",
            "REGISTRY_AUTH_FILE": "REMOTE_SENTINEL",
            "CONTAINER_HOST": "REMOTE_SENTINEL",
            "CONTAINER_CONNECTION": "REMOTE_SENTINEL",
            "XDG_RUNTIME_DIR": "REMOTE_SENTINEL",
        })
        self.mock_podman()

    def mock_podman(self, info="true linux amd64 false", version="podman version 6.2.1"):
        # All observed commands are restricted to the two read-only requests.
        mock = self.bin / "podman"
        mock.write_text(
            "#!/usr/bin/env bash\n"
            "set -eu\n"
            f"log={shlex.quote(str(self.log))}\n"
            'printf "%q " "$@" >> "$log"\nprintf "\\n" >> "$log"\n'
            '[[ ! -v DOCKER_HOST && ! -v DOCKER_CONTEXT && ! -v CONTAINER_HOST '
            '&& ! -v CONTAINER_CONNECTION ]] || exit 81\n'
            '[[ $XDG_RUNTIME_DIR == "/run/user/$EUID" '
            '&& $DOCKER_CONFIG == /tmp/craftos-install-check.*/docker '
            '&& $REGISTRY_AUTH_FILE == /tmp/craftos-install-check.*/auth.json ]] || exit 82\n'
            '[[ $(cat "$REGISTRY_AUTH_FILE") == "{}" && -d $DOCKER_CONFIG ]] || exit 83\n'
            '[[ $(stat -c "%a" -- "${DOCKER_CONFIG%/*}") == 700 ]] || exit 84\n'
            'printf "profile=%s\\n" "${DOCKER_CONFIG%/*}" >> "$log"\n'
            '[[ $1 == --remote=false ]] || exit 85\n'
            'shift\n'
            'if [[ $# == 1 && $1 == --version ]]; then\n'
            f"  printf '%s\\n' {shlex.quote(version)}\n"
            'elif [[ $# == 3 && $1 == info && $2 == --format '
            "&& $3 == '{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}' ]]; then\n"
            f"  printf '%s\\n' {shlex.quote(info)}\n"
            "else\n"
            "  exit 86\n"
            "fi\n",
            encoding="utf-8",
        )
        mock.chmod(0o700)

    def invoke(self, *, command="check", extra_args=(), **overrides):
        options = {
            "engine": "podman",
            "revision": REVISION,
            "backend-dir": self.backend,
            "web-dir": self.web,
            "state-dir": self.state,
            "https-port": free_port(),
            "min-free-mib": 1,
        }
        options.update(overrides)
        argv = [str(INSTALL), command]
        for key, value in options.items():
            argv += [f"--{key}", str(value)]
        argv.extend(extra_args)
        return subprocess.run(
            argv, env=self.env, cwd=self.root, capture_output=True, text=True,
            timeout=40, check=False,
        )

    def assert_refused(self, result, detail):
        self.assertNotEqual(result.returncode, 0, result.stdout)
        self.assertIn(detail, result.stderr)
        self.assertNotIn("Vorprüfung bestanden", result.stdout)
        self.assertNotIn("REMOTE_SENTINEL", result.stdout + result.stderr)

    def assert_before_engine(self):
        self.assertFalse(self.log.exists(), "Engine must not run after input failure")

    def snapshot(self):
        return {
            str(path.relative_to(self.root)): (
                path.stat().st_mode, path.read_bytes() if path.is_file() else None
            )
            for path in self.root.rglob("*")
            if path != self.log
        }

    def indexed_options(self):
        # Exercise the actual build-side generator and host-side shell check.
        bundle = self.root / "candidate bundle"
        bundle.mkdir(exist_ok=True)
        for folder, source in (("backend", self.backend), ("web", self.web)):
            target = bundle / folder
            target.mkdir(exist_ok=True)
            for path in source.iterdir():
                (target / path.name).write_bytes(path.read_bytes())
        result = subprocess.run(
            [sys.executable, str(ROOT / "tools/installer_index.py"), "generate",
             "--root", str(bundle), "--revision", REVISION],
            capture_output=True, check=True, timeout=5,
        )
        index = self.root / "candidate.index"
        index.write_bytes(result.stdout)
        return {"index": index, "expected-index-sha256": sha(result.stdout)}

    def plan_options(self):
        return {**self.indexed_options(), "installation": "09f34ea9-9508-45e8-946f-f5ffbf8f6df5"}

    def mutate_on_mock_info(self, shell):
        mock = self.bin / "podman"
        content = mock.read_text()
        # The synthetic fixture simulates a concurrent writer during the
        # otherwise-read-only engine observation. No real engine is contacted.
        marker = "elif [[ $# == 3 && $1 == info"
        self.assertEqual(content.count(marker), 1)
        position = content.index("\n", content.index(marker)) + 1
        mock.write_text(content[:position] + "  " + shell + "\n" + content[position:])


class InstallerPreflightTests(InstallerFixture):
    def test_exact_candidates_read_only_local_engine(self):
        before = self.snapshot()
        result = self.invoke()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("Vorprüfung bestanden – nicht installiert", result.stdout)
        self.assertIn("keine Produktionsfreigabe", result.stdout)
        self.assertIn("keine Signatur", result.stdout)
        self.assertNotIn("REMOTE_SENTINEL", result.stdout + result.stderr)
        self.assertEqual(before, self.snapshot())
        calls = self.log.read_text().splitlines()
        self.assertEqual(len(calls), 4)
        self.assertEqual(calls[0], "--remote=false --version ")
        self.assertTrue(calls[2].startswith("--remote=false info --format "))
        self.assertEqual(calls[1], calls[3])
        self.assertTrue(calls[1].startswith("profile=/tmp/craftos-install-check."))
        self.assertFalse(Path(calls[1].removeprefix("profile=")).exists())

    def test_expected_revision_does_not_come_from_download(self):
        result = self.invoke(revision="b" * 40)
        self.assert_refused(result, "erwartete reguläre Kandidatendatei")
        self.assert_before_engine()

    def test_mixed_revision_artifacts(self):
        for path in self.web.iterdir():
            path.unlink()
        candidate(self.web, "web", "tar.gz", revision="b" * 40)
        self.assert_refused(self.invoke(), "erwartete reguläre Kandidatendatei")
        self.assert_before_engine()

    def test_archive_tamper(self):
        (self.backend / self.backend_archive).write_bytes(b"altered")
        self.assert_refused(self.invoke(), "Prüfsumme oder exaktes Manifest")
        self.assert_before_engine()

    def test_manifest_path_injection_never_evaluated(self):
        sentinel = self.root / "external"
        sentinel.write_bytes(b"external fixture")
        manifest = self.backend / "SHA256SUMS"
        manifest.write_text(
            f"{sha(sentinel.read_bytes())}  ../external\n"
            f"{sha((self.backend / 'BUILD-INFO.txt').read_bytes())}  BUILD-INFO.txt\n",
            encoding="ascii",
        )
        before = sentinel.read_bytes()
        self.assert_refused(self.invoke(), "Prüfsumme oder exaktes Manifest")
        self.assertEqual(sentinel.read_bytes(), before)
        self.assert_before_engine()

    def test_manifest_extra_line_missing_newline_or_wrong_basename(self):
        manifest = self.web / "SHA256SUMS"
        original = manifest.read_bytes()
        for bad in (original + b"\n", original[:-1], original.replace(
            self.web_archive.encode(), b"./" + self.web_archive.encode()
        )):
            with self.subTest(bad=bad):
                manifest.write_bytes(bad)
                self.assert_refused(self.invoke(), "Prüfsumme oder exaktes Manifest")
                self.assert_before_engine()

    def test_build_info_wrong_commit_or_extra_field(self):
        info = self.web / "BUILD-INFO.txt"
        original = info.read_bytes()
        for bad in (original.replace(REVISION.encode(), b"b" * 40),
                    original + b"approval=not-proven\n"):
            with self.subTest(bad=bad):
                info.write_bytes(bad)
                manifest = self.web / "SHA256SUMS"
                manifest.write_text(
                    f"{sha((self.web / self.web_archive).read_bytes())}  {self.web_archive}\n"
                    f"{sha(bad)}  BUILD-INFO.txt\n", encoding="ascii",
                )
                self.assert_refused(self.invoke(), "BUILD-INFO passt nicht")
                self.assert_before_engine()

    def test_extra_hidden_and_missing_files(self):
        extra = self.web / ".unexpected"
        extra.write_text("extra", encoding="ascii")
        self.assert_refused(self.invoke(), "genau drei Kandidatendateien")
        extra.unlink()
        (self.web / "SHA256SUMS").unlink()
        self.assert_refused(self.invoke(), "genau drei Kandidatendateien")
        self.assert_before_engine()

    def test_symbolic_or_hardlinked_artifact_rejected(self):
        archive = self.backend / self.backend_archive
        outside = self.root / "external archive"
        archive.rename(outside)
        archive.symlink_to(outside)
        self.assert_refused(self.invoke(), "erwartete reguläre Kandidatendatei")
        archive.unlink()
        os.link(outside, archive)
        self.assert_refused(self.invoke(), "erwartete reguläre Kandidatendatei")
        self.assert_before_engine()

    def test_symbolic_parent_directory_rejected(self):
        aliases = self.root / "aliases"
        aliases.symlink_to(self.root, target_is_directory=True)
        self.assert_refused(
            self.invoke(**{"backend-dir": aliases / self.backend.name}),
            "absolutes lesbares Paketverzeichnis ohne Verknüpfungen",
        )
        self.assert_refused(
            self.invoke(**{"state-dir": aliases / self.state.name}),
            "privat (0700)",
        )
        self.assert_before_engine()

    def test_private_existing_empty_state_directory_only(self):
        self.state.chmod(0o755)
        self.assert_refused(self.invoke(), "privat (0700)")
        self.state.chmod(0o700)
        marker = self.state / ".existing-customer-data"
        marker.write_bytes(b"synthetic data")
        self.assert_refused(self.invoke(), "Datenverzeichnis ist nicht leer")
        self.assertEqual(marker.read_bytes(), b"synthetic data")
        missing = self.root / "not-created"
        self.assert_refused(self.invoke(**{"state-dir": missing}), "privat (0700)")
        self.assertFalse(missing.exists())
        self.assert_before_engine()

    def test_insufficient_space_before_engine(self):
        fake_df = self.bin / "df"
        fake_df.write_text("#!/bin/sh\nprintf 'Avail\\n1\\n'\n", encoding="ascii")
        fake_df.chmod(0o700)
        self.assert_refused(self.invoke(), "Mindestfreiraum nicht vorhanden")
        self.assert_before_engine()

    def test_actual_local_port_in_use_is_refused_and_not_stopped(self):
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as listener:
            listener.bind(("127.0.0.1", 0))
            listener.listen(1)
            address = listener.getsockname()
            self.assert_refused(
                self.invoke(**{"https-port": address[1]}), "HTTPS-Port bereits in Verwendung"
            )
            self.assertEqual(listener.getsockname(), address)
        self.assert_before_engine()

    def test_rootful_wrong_arch_remote_or_malformed_engine_refused(self):
        for info in ("false linux amd64 false", "true linux arm64 false",
                     "true linux amd64 true", "REMOTE_SENTINEL"):
            with self.subTest(info=info):
                self.mock_podman(info=info)
                self.assert_refused(self.invoke(), "Rootless-Podman auf Linux/amd64")
        self.mock_podman(version="REMOTE_SENTINEL")
        self.assert_refused(self.invoke(), "Podman-Version nicht eindeutig")

    def test_docker_wrapper_is_not_a_supported_engine(self):
        mock = self.bin / "docker"
        mock.write_text("#!/bin/sh\nprintf 'podman version 6.2.1\\n'\n", encoding="ascii")
        mock.chmod(0o700)
        self.assert_refused(self.invoke(engine="docker"), "Echte lokale Docker Engine >=28")
        self.assert_before_engine()

    def test_independently_pinned_index_matches_generator(self):
        options = self.indexed_options()
        before = self.snapshot()
        result = self.invoke(**options)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("sechs Dateien, Revision, Größen und unabhängiger Digest", result.stdout)
        self.assertEqual(before, self.snapshot())

    def test_index_requires_both_options_and_exact_digest(self):
        options = self.indexed_options()
        for bad in ({"index": options["index"]},
                    {"expected-index-sha256": options["expected-index-sha256"]},
                    {**options, "expected-index-sha256": "B" * 64},
                    {**options, "expected-index-sha256": "b" * 64}):
            self.assert_refused(self.invoke(**bad), "Index")
            self.assert_before_engine()

    def test_locally_rehashed_archive_does_not_match_pinned_index(self):
        options = self.indexed_options()
        archive = self.backend / self.backend_archive
        archive.write_bytes(b"locally modified candidate")
        info = self.backend / "BUILD-INFO.txt"
        (self.backend / "SHA256SUMS").write_text(
            f"{sha(archive.read_bytes())}  {archive.name}\n{sha(info.read_bytes())}  BUILD-INFO.txt\n",
            encoding="ascii",
        )
        self.assert_refused(self.invoke(**options), "kanonische Kandidatenindex")
        self.assert_before_engine()

    def test_rehashed_noncanonical_index_refused(self):
        options = self.indexed_options()
        index = options["index"]
        original = index.read_bytes()
        rows = original.splitlines(keepends=True)
        for bad in (original + rows[-1], original[:-1], original.replace(b"candidate-only", b"production"),
                    original.replace(b"member=backend/", b"member=../backend/"),
                    original.replace(b"\t", b" ", 1),
                    original.replace(b"revision=" + REVISION.encode(), b"revision=" + b"b" * 40),
                    b"".join(rows[:-2] + [rows[-1], rows[-2]]),
                    original + b"unknown=field\n"):
            with self.subTest(bad=bad):
                index.write_bytes(bad)
                self.assert_refused(self.invoke(index=index, **{"expected-index-sha256": sha(bad)}),
                                    "kanonische Kandidatenindex")
                self.assert_before_engine()

    def test_index_rejects_noncanonical_linked_or_oversized_file(self):
        options = self.indexed_options()
        index = options["index"]
        link = self.root / "index-link"
        link.symlink_to(index)
        self.assert_refused(self.invoke(**{**options, "index": link}), "kanonische reguläre Datei")
        link.unlink()
        os.link(index, link)
        self.assert_refused(self.invoke(**options), "kanonische reguläre Datei")
        link.unlink()
        index.write_bytes(b"x" * 4097)
        self.assert_refused(self.invoke(index=index, **{"expected-index-sha256": sha(index.read_bytes())}),
                            "Indexgröße")
        self.assert_before_engine()

    def test_indexed_archive_and_metadata_size_limits_before_hash(self):
        options = self.indexed_options()
        archive = self.backend / self.backend_archive
        original = archive.read_bytes()
        with archive.open("r+b") as output:
            output.truncate(8 * 1024**3 + 1)
        self.assert_refused(self.invoke(**options), "Archiv zu groß")
        self.assert_before_engine()
        archive.write_bytes(original)
        (self.backend / "BUILD-INFO.txt").write_bytes(b"x" * 4097)
        self.assert_refused(self.invoke(**options), "Metadaten zu groß")
        self.assert_before_engine()

    def test_invalid_revision_port_and_storage_bounds(self):
        for overrides, hint in (
            ({"revision": "main"}, "Commit-SHA"),
            ({"https-port": "08080"}, "HTTPS-Port"),
            ({"https-port": 443}, "HTTPS-Port"),
            ({"https-port": 65536}, "HTTPS-Port"),
            ({"min-free-mib": 0}, "Mindestfreiraum"),
            ({"min-free-mib": 1048577}, "Mindestfreiraum"),
            ({"engine": "remote"}, "Engine muss"),
        ):
            with self.subTest(overrides=overrides):
                self.assert_refused(self.invoke(**overrides), hint)
        self.assert_before_engine()

    def assert_plan_refused(self, result, detail):
        self.assert_refused(result, detail)
        self.assertNotIn("Installationsplan (Kandidat", result.stdout)
        self.assertNotIn("Plan erstellt", result.stdout)

    def test_plan_exact_candidate_layout_is_read_only(self):
        options = self.plan_options()
        before = self.snapshot()
        result = self.invoke(command="plan", **options)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("Installationsplan (Kandidat, nicht ausführbar, noch nicht installiert)", result.stdout)
        self.assertIn("Plan erstellt – nicht installiert", result.stdout)
        self.assertIn("Namen/Labels nicht in der Engine überprüft", result.stdout)
        self.assertIn("kein Dienst gestartet, keine Produktionsfreigabe", result.stdout)
        self.assertIn("keine Signatur", result.stdout)
        self.assertIn(options["installation"], result.stdout)
        prefix = "craftos-" + options["installation"].replace("-", "")
        for suffix in ("private", "postgres", "migrator", "host", "pgdata", "identity-keys"):
            self.assertIn(prefix + "-" + suffix, result.stdout)
        self.assertIn("/var/lib/postgresql", result.stdout)
        self.assertIn("/run/craftos/host/identity-keys", result.stdout)
        self.assertIn("secrets/migrator/migration.conn", result.stdout)
        self.assertIn("secrets/host/runtime.conn", result.stdout)
        self.assertIn("VerifyFull", result.stdout)
        self.assertIn("127.0.0.1:", result.stdout)
        self.assertIn("geprüfte Images (BL-004)", result.stdout)
        self.assertIn(options["expected-index-sha256"], result.stdout)
        self.assertIn("persistent\\ state", result.stdout)
        self.assertNotIn("REMOTE_SENTINEL", result.stdout + result.stderr)
        self.assertEqual(before, self.snapshot())
        calls = self.log.read_text().splitlines()
        self.assertEqual(len(calls), 4)
        self.assertEqual(calls[0], "--remote=false --version ")
        self.assertTrue(calls[2].startswith("--remote=false info --format "))
        self.assertEqual(calls[1], calls[3])
        self.assertFalse(Path(calls[1].removeprefix("profile=")).exists())

    def test_plan_requires_explicit_uuid_and_independent_index(self):
        options = self.plan_options()
        for missing in ("installation", "index", "expected-index-sha256"):
            supplied = {key: value for key, value in options.items() if key != missing}
            self.assert_plan_refused(self.invoke(command="plan", **supplied),
                                     "UUIDv4" if missing == "installation" else "Indexoptionen")
        self.assert_before_engine()

    def test_plan_rejects_noncanonical_uuid(self):
        options = self.plan_options()
        for value in ("09F34EA9-9508-45E8-946F-F5FFBF8F6DF5",
                      "09f34ea9-9508-15e8-946f-f5ffbf8f6df5",
                      "09f34ea9-9508-45e8-046f-f5ffbf8f6df5",
                      "09f34ea9950845e8946ff5ffbf8f6df5", "not-a-uuid"):
            self.assert_plan_refused(self.invoke(command="plan", **{**options, "installation": value}), "UUIDv4")
        self.assert_before_engine()

    def test_installation_option_not_for_check_or_repeatable(self):
        options = self.plan_options()
        self.assert_refused(self.invoke(**options), "Unbekannte Option")
        self.assert_plan_refused(self.invoke(command="plan", extra_args=("--installation", options["installation"]),
                                             **options), "Doppelte Option")
        self.assert_before_engine()

    def test_plan_rejects_wrong_pinned_index(self):
        options = self.plan_options()
        self.assert_plan_refused(self.invoke(command="plan", **{**options, "expected-index-sha256": "b" * 64}),
                                 "unabhängig vorgegebenem Digest")
        self.assert_before_engine()

    def test_plan_rejects_private_state_violations(self):
        options = self.plan_options()
        self.state.chmod(0o755)
        self.assert_plan_refused(self.invoke(command="plan", **options), "leerem privatem Zustand")
        self.state.chmod(0o700)
        marker = self.state / ".existing"
        marker.write_bytes(b"untouched")
        self.assert_plan_refused(self.invoke(command="plan", **options), "leerem privatem Zustand")
        self.assertEqual(marker.read_bytes(), b"untouched")
        marker.unlink()
        alias = self.root / "state alias"
        alias.symlink_to(self.state, target_is_directory=True)
        self.assert_plan_refused(self.invoke(command="plan", **{**options, "state-dir": alias}), "leerem privatem Zustand")
        control = self.root / "state\033control"
        control.mkdir(mode=0o700)
        self.assert_plan_refused(self.invoke(command="plan", **{**options, "state-dir": control}), "leerem privatem Zustand")
        self.assertNotIn("\033", self.invoke(command="plan", **{**options, "state-dir": control}).stderr)
        self.assert_before_engine()

    def test_plan_rejects_linked_index_and_archive(self):
        options = self.plan_options()
        alias = self.root / "index alias"
        alias.symlink_to(options["index"])
        self.assert_plan_refused(self.invoke(command="plan", **{**options, "index": alias}), "kanonischen Kandidatendateien")
        path = self.backend / self.backend_archive
        other = self.root / "external"
        path.rename(other)
        os.link(other, path)
        self.assert_plan_refused(self.invoke(command="plan", **options), "kanonischen Kandidatendateien")
        self.assert_before_engine()

    def test_plan_refuses_wrong_engine(self):
        options = self.plan_options()
        self.mock_podman(info="false linux amd64 false")
        self.assert_plan_refused(self.invoke(command="plan", **options), "Rootless-Podman")
        self.assertEqual(list(self.state.iterdir()), [])

    def test_plan_detects_state_change_after_preflight(self):
        options = self.plan_options()
        marker = self.state / ".concurrent"
        self.mutate_on_mock_info("printf '%s' concurrent > " + shlex.quote(str(marker)))
        self.assert_plan_refused(self.invoke(command="plan", **options), "während der Prüfung geändert")
        self.assertEqual(marker.read_bytes(), b"concurrent")

    def test_plan_detects_state_replacement_after_preflight(self):
        options = self.plan_options()
        previous = self.root / "previous"
        self.mutate_on_mock_info("mv -- " + shlex.quote(str(self.state)) + " " + shlex.quote(str(previous))
                                 + "; mkdir -m 700 -- " + shlex.quote(str(self.state)))
        self.assert_plan_refused(self.invoke(command="plan", **options), "während der Prüfung geändert")
        self.assertTrue(previous.is_dir() and self.state.is_dir())

    def test_plan_detects_candidate_change_after_preflight(self):
        options = self.plan_options()
        path = self.backend / self.backend_archive
        self.mutate_on_mock_info("printf '%s' changed > " + shlex.quote(str(path)))
        self.assert_plan_refused(self.invoke(command="plan", **options), "während der Prüfung geändert")
        self.assertEqual(path.read_bytes(), b"changed")

    def test_plan_detects_index_change_after_preflight(self):
        options = self.plan_options()
        self.mutate_on_mock_info("printf '%s' changed > " + shlex.quote(str(options["index"])))
        self.assert_plan_refused(self.invoke(command="plan", **options), "während der Prüfung geändert")
        self.assertEqual(options["index"].read_bytes(), b"changed")


if __name__ == "__main__":
    unittest.main()
