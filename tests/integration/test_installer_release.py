"""Synthetic-only Ed25519 fixtures. No key material leaves this disposable test."""
import fcntl
import io
import json
import os
from pathlib import Path
import shlex
import shutil
import subprocess
import sys
import tarfile
import time
import unittest
from unittest.mock import patch

from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "project"))
from test_install_preflight import INSTALL, REVISION, ROOT, InstallerFixture, free_port, sha
from test_install_pair import INSTALLER, ROLES, SET, SNAPSHOT, encoded, private


HELPER = ROOT / "tools/installer_release.py"
VERIFIER = sha(b"separate synthetic verifier")
SCOPE = dict(profile="synthetic-only", repository="rygos/CraftOS", channel="synthetic", platform="linux/amd64")
EVIDENCE = ("tests", "scan", "sbom", "licences")
INVALID_POINTS = {
    "identity": b"\x01" + bytes(31),
    "noncanonical": b"\xff" * 32,
    "small-order": b"\xec" + b"\xff" * 30 + b"\x7f",
    "zero": bytes(32),
    # libsodium's not_main_subgroup_p from the CVE-2025-69277 fix, rejected at L145.
    # https://github.com/jedisct1/libsodium/blob/ad3004ec8731730e93fcfbbc824e67eadc1c1bae/test/default/core_ed25519.c#L16-L19
    "mixed-order": bytes.fromhex("9599999999999999999999999999999999999999999999999999999999999999"),
}


def public(key):
    return key.public_key().public_bytes(Encoding.Raw, PublicFormat.Raw)


def signer_ids(origin, approval):
    return sha(public(origin)), sha(public(approval))


def frame(data):
    return str(len(data)).encode() + b"\n" + data


def record(fields, changes=None):
    return encoded([f"{key}={value}" for key, value in {**fields, **(changes or {})}.items()])


def images(*, architecture="amd64", config_size_delta=0, layer_change=False, roles=ROLES):
    """Build real small tar layers and their canonical synthetic OCI descriptors."""
    body = bytearray(b"format=craftos-synthetic-images-v1\n")
    identities = {}
    for role in roles:
        raw = io.BytesIO()
        with tarfile.open(fileobj=raw, mode="w", format=tarfile.USTAR_FORMAT) as archive:
            member = tarfile.TarInfo(f"{role}.txt")
            payload = role.encode()
            member.size = len(payload)
            archive.addfile(member, io.BytesIO(payload))
        layer = raw.getvalue()
        diff_id = f"sha256:{sha(layer)}"
        config = json.dumps({
            "architecture": architecture,
            "config": {"Labels": {"org.craftos.synthetic.role": role, "org.opencontainers.image.revision": REVISION}},
            "os": "linux", "rootfs": {"diff_ids": [diff_id], "type": "layers"},
        }, separators=(",", ":")).encode()
        manifest = json.dumps({
            "config": {"digest": f"sha256:{sha(config)}", "mediaType": "application/vnd.oci.image.config.v1+json",
                       "size": len(config) + config_size_delta},
            "layers": [{"digest": diff_id, "mediaType": "application/vnd.oci.image.layer.v1.tar", "size": len(layer)}],
            "mediaType": "application/vnd.oci.image.manifest.v1+json", "schemaVersion": 2,
        }, separators=(",", ":")).encode()
        if layer_change:
            layer = layer[:-1] + b"X"
        body.extend(f"role={role}\n".encode() + frame(layer) + frame(config) + frame(manifest))
        identities[f"image.{role}"] = f"sha256:{sha(manifest)},sha256:{sha(config)}"
    return bytes(body), identities


class ReleaseFixture(InstallerFixture):
    def setUp(self, *, port=None):
        super().setUp()
        self.now = int(time.time())
        self.root_key, self.origin, self.approval = (Ed25519PrivateKey.generate() for _ in range(3))
        self.signer_history = [
            signer_ids(Ed25519PrivateKey.generate(), Ed25519PrivateKey.generate()) for _ in range(2)
        ] + [signer_ids(self.origin, self.approval)]
        self.media, self.proof, self.trust, self.current = (
            self.root / name for name in ("inert media", "reports", "independent trust", "protected checkpoint"))
        for directory in (self.media, self.proof, self.trust, self.current):
            directory.mkdir(mode=0o700)
        self.members = (
            self.current / "current.v1", self.trust / "anchor.pub", self.trust / "status.v1", self.trust / "status.sig",
            self.proof / "release.v1", self.media / "release.manifest", self.media / "provenance.bundle",
            self.media / "approval.bundle", *(self.proof / f"{name}.evidence" for name in EVIDENCE),
            self.media / "release.bundle", self.media / "installer.bundle",
        )
        self.opts = {**self.plan_options(), "https-port": free_port() if port is None else port}
        self.pins = {
            "engine": "podman", "revision": REVISION, "state-dir": self.state,
            **{name: value for name, value in self.opts.items() if name != "index"},
            "installer-revision": INSTALLER, "media-dir": self.media, "proof-dir": self.proof,
            "trust-dir": self.trust, "checkpoint-dir": self.current, "verifier-sha256": VERIFIER,
            "expected-anchor-sha256": sha(public(self.root_key)),
        }
        self.issue()

    def issue(self, *, status=None, checkpoint=None, release=None, media=None, image_args=None,
              installer=b"synthetic installer bytes", signers=None, changes=None, public_keys=None):
        """Independent test issuer. Re-sign and re-pin malformed cases deliberately."""
        anchor, origin, approval = public_keys or (public(self.root_key), public(self.origin), public(self.approval))
        alter = changes or {}

        def changed(name, data):
            return alter[name](data) if name in alter else data

        authority, builder, reviewer = signers or (self.root_key, self.origin, self.approval)
        trust = changed("trust", record(dict(
            format="craftos-offline-trust-v1", **SCOPE, anchor_sha256=sha(anchor), epoch=3,
            valid_from=self.now - 3600, expires=self.now + 7200, origin_key=origin.hex(),
            origin_status="active", approval_key=approval.hex(), approval_status="active",
        ), status))
        reports = {name: f"synthetic report {name}".encode() for name in EVIDENCE}
        bundle, identities = images(**(image_args or {}))
        bundle = changed("bundle", bundle)
        index = self.pins["expected-index-sha256"]
        manifest = changed("media", record(dict(
            manifest_format="craftos-candidate-media-v1", repository="rygos/CraftOS", platform="linux/amd64",
            release_version=REVISION, installer_version=INSTALLER, index_sha256=index,
            release_sha256=sha(bundle), installer_sha256=sha(installer), **identities,
        ), media))
        statement = changed("release", record(dict(
            format="craftos-offline-release-v1", **SCOPE, origin_sha256=sha(origin), approval_sha256=sha(approval),
            epoch=3, sequence=42, valid_from=self.now - 300, expires=self.now + 3600,
            release_version="2.10.0", installer_version="1.2.0", release_commit=REVISION, installer_commit=INSTALLER,
            index_sha256=index, manifest_sha256=sha(manifest), release_sha256=sha(bundle),
            installer_sha256=sha(installer), **{f"{name}_sha256": sha(data) for name, data in reports.items()},
        ), release))
        signed = frame(statement) + frame(manifest)
        proof = changed("proof", builder.sign(b"craftos-origin-v1\n" + signed))
        decision = changed("decision", reviewer.sign(b"craftos-approval-v1\n" + signed + proof))
        previous = dict(history="installed", last_sequence=41, last_release_version="2.9.9",
                        last_release_commit="d" * 40, last_index_sha256=sha(b"previous index"),
                        last_installer_version="1.1.0", last_installer_commit="c" * 40,
                        last_installer_sha256=sha(b"older"))
        if checkpoint and checkpoint.get("history") == "empty":
            previous = dict(history="empty", last_sequence=0)
        history = {f"signers_{i}": ",".join(pair) for i, pair in enumerate(self.signer_history, 1)}
        current = changed("current", record(dict(
            format="craftos-offline-checkpoint-v1", verifier_sha256=self.pins["verifier-sha256"], **SCOPE,
            installation=self.pins["installation"], anchor_sha256=sha(anchor), anchor_status="active",
            anchor_valid_from=self.now - 86400, anchor_expires=self.now + 86400,
            observed=self.now - 60, expires=self.now + 1200,
            status_sha256=sha(trust), key_history="all-from-1-v1", previous_epoch=len(history),
            **history, **previous,
            statement_sha256=sha(statement), provenance_sha256=sha(proof), approval_sha256=sha(decision),
        ), checkpoint))
        contents = (current, anchor, trust, changed("authority", authority.sign(trust)), statement, manifest,
                    proof, decision, *reports.values(), bundle, installer)
        for path, data in zip(self.members, contents, strict=True):
            private(path, data)
        self.pins["expected-checkpoint-sha256"] = sha(current)

    def verify(self, *, extra=(), env=None, deadline=30, grace=90, **changes):
        argv = [str(INSTALL), "verify-release"]
        for key, value in {**self.pins, **changes}.items():
            if value is not None:
                argv += [f"--{key}", str(value)]
        # Send TERM first so the launcher's EXIT trap can clean up even
        # when a native run exhausts the remaining suite budget.
        result = subprocess.run(["timeout", f"--kill-after={grace}s", f"{deadline}s", *argv, *extra],
                                cwd=self.root, env=env or self.env, capture_output=True, text=True, check=False)
        self.assertIn(result.returncode, (0, 1))
        for token in (str(self.root), "REMOTE_SENTINEL", "synthetic report", self.pins["expected-checkpoint-sha256"],
                      self.pins["expected-anchor-sha256"], self.pins["installation"]):
            self.assertNotIn(token, result.stdout + result.stderr)
        return result


class SignedReleaseTests(ReleaseFixture):
    """Native helper entry point, including semantic failures after valid signatures."""

    def stream(self):
        return b"".join(frame(path.read_bytes()) for path in self.members)

    def check(self, passed=False, *, data=None, extra=(), **changes):
        pins = {**self.pins, **changes}
        arguments = [pins[key] for key in ("verifier-sha256", "expected-anchor-sha256", "expected-checkpoint-sha256",
                                           "installation", "revision", "installer-revision", "expected-index-sha256")]
        result = subprocess.run([sys.executable, "-I", "-B", str(HELPER), *arguments, *extra], cwd=self.root,
                                input=self.stream() if data is None else data, capture_output=True, timeout=10)
        self.assertEqual(result.stderr, b"")
        self.assertEqual(result.returncode, 0 if passed else 1)
        self.assertEqual(result.stdout, b"craftos-synthetic-verification-v1\n" if passed else b"")

    def test_exact_signed_upgrade_including_unchanged_installer(self):
        self.check(True)
        large = b"X" * (1024**2 + 37)
        self.issue(installer=large)
        self.check(True)
        self.issue(checkpoint=dict(last_installer_version="1.2.0", last_installer_commit=INSTALLER,
                                   last_installer_sha256=sha(large)), installer=large)
        self.check(True)

    def test_only_explicit_empty_protected_history_allows_sequence_one(self):
        self.issue(checkpoint=dict(history="empty"), release=dict(sequence=1))
        self.check(True)
        for checkpoint in (dict(last_sequence=0), dict(history="empty", last_sequence=41),
                           dict(history="empty", last_release_version="1.0.0"), dict(history="reset")):
            self.issue(checkpoint=checkpoint, release=dict(sequence=1))
            self.check()
        self.issue(checkpoint=dict(history="empty"))
        self.check()

    def test_invalid_root_origin_approval_signatures_and_wrong_signers_even_when_repinned(self):
        for name in ("authority", "proof", "decision"):
            for op in (lambda value: value[:-1] + bytes([value[-1] ^ 1]), lambda value: value[:-1],
                       lambda value: value + b"\x00"):
                with self.subTest(signature=name):
                    self.issue(changes={name: op})
                    self.check()
        for i in range(3):
            keys = [self.root_key, self.origin, self.approval]
            keys[i] = Ed25519PrivateKey.generate()
            self.issue(signers=keys)
            self.check()
        self.issue(changes={"decision": lambda _: self.approval.sign(self.members[4].read_bytes())})
        self.check()

    def test_invalid_public_points_refused_before_trust_or_signature_use(self):
        with patch.object(sys, "path", [str(ROOT / "tools"), *sys.path]):
            import installer_release as verifier
        for label, raw in INVALID_POINTS.items():
            with self.subTest(vector=label), patch.object(verifier, "Ed25519PublicKey") as provider:
                with self.assertRaises(verifier.Refused):
                    verifier.VerificationKey.load(raw)
                provider.from_public_bytes.assert_not_called()
            for role in range(3):
                with self.subTest(vector=label, role=role):
                    keys = [public(self.root_key), public(self.origin), public(self.approval)]
                    keys[role] = raw
                    self.pins["expected-anchor-sha256"] = sha(keys[0])
                    self.signer_history[-1] = sha(keys[1]), sha(keys[2])
                    self.issue(public_keys=keys)
                    self.check()
                    pins = verifier.Pins(VERIFIER, sha(keys[0]), self.pins["expected-checkpoint-sha256"],
                                         self.pins["installation"], REVISION, INSTALLER,
                                         self.pins["expected-index-sha256"])
                    # Isolate key validation. Even assuming every signature
                    # succeeds, no malformed key may enter a trust decision.
                    with patch.object(verifier.VerificationKey, "verify") as signatures:
                        with self.assertRaises(verifier.Refused):
                            verifier.verify_trust(io.BytesIO(self.stream()), pins, self.now)
                    self.assertEqual(signatures.call_count, 0 if role == 0 else 1)

    def test_point_validator_required_without_fallback(self):
        with patch.object(sys, "path", [str(ROOT / "tools"), *sys.path]):
            import installer_release as verifier
        raw = public(self.root_key)
        self.assertEqual(verifier.VerificationKey.load(raw).fingerprint, sha(raw))
        for data in (raw[:-1], raw + b"\x00"):
            with self.assertRaises(verifier.Refused):
                verifier.VerificationKey.load(data)
        with patch.object(verifier.ctypes, "CDLL", side_effect=OSError):
            with self.assertRaises(verifier.Refused):
                verifier.VerificationKey.load(raw)
        with patch.object(verifier.ctypes, "CDLL", return_value=object()):
            with self.assertRaises(verifier.Refused):
                verifier.VerificationKey.load(raw)
        for initialized, valid in ((-1, 1), (0, -1), (1, 2)):
            with patch.object(verifier.ctypes, "CDLL") as library:
                library.return_value.sodium_init.return_value = initialized
                library.return_value.crypto_core_ed25519_is_valid_point.return_value = valid
                with self.assertRaises(verifier.Refused):
                    verifier.VerificationKey.load(raw)

    def test_different_authorised_bytes_still_need_the_specific_external_checkpoint(self):
        old = self.members[0].read_bytes()
        pin = sha(old)
        self.issue(installer=b"unrequested substitute")
        self.check(**{"expected-checkpoint-sha256": pin})
        self.members[0].write_bytes(old)
        self.check(**{"expected-checkpoint-sha256": pin})

    def test_scope_and_expected_identity_never_come_from_the_package(self):
        for key, value in (("revision", "f" * 40), ("installer-revision", "d" * 40),
                           ("expected-anchor-sha256", "1" * 64), ("expected-index-sha256", "f" * 64),
                           ("verifier-sha256", "2" * 64), ("installation", "44444444-4444-4444-8444-444444444444")):
            with self.subTest(key=key):
                self.check(**{key: value})
        for key, value in (("repository", "other/CraftOS"), ("platform", "linux/arm64"), ("profile", "production"),
                           ("channel", "stable"), ("release_commit", "refs/heads/main"), ("installer_commit", "latest"),
                           ("release_commit", "e" * 40), ("index_sha256", "1" * 64), ("manifest_sha256", "1" * 64),
                           ("release_sha256", "0" * 64), ("installer_sha256", "1" * 64), ("sbom_sha256", "1" * 64),
                           ("approval_sha256", "0" * 64), ("origin_sha256", "f" * 64)):
            with self.subTest(field=key):
                self.issue(release={key: value})
                self.check()

    def test_canonical_records_even_when_all_signers_and_external_checksum_agree(self):
        for name in ("release", "media", "current", "trust"):
            for transform in (
                lambda data: data[:-1], lambda data: data.replace(b"\n", b"\r\n"),
                lambda data: b"\xef\xbb\xbf" + data, lambda data: data + b"\x00",
                lambda data: data + b"../alternative=ok\n", lambda data: data + b"\n",
                lambda data: data.replace(b"linux/", b"linux/\xff"),
                lambda data: data.replace(b"linux/", b"linux/\x00"),
                lambda data: data.split(b"\n", 1)[0] + b"\n" + data,
                lambda data: b"\n".join(data.split(b"\n", 2)[1::-1] + [data.split(b"\n", 2)[2]]),
            ):
                with self.subTest(record=name):
                    self.issue(changes={name: transform})
                    self.check()

    def test_rollback_replay_gaps_and_same_version_replacements_stop(self):
        for release in (
            dict(sequence=40), dict(sequence=41), dict(sequence=43), dict(sequence="042"),
            dict(sequence="+42"), dict(sequence="0"), dict(sequence="42.0"), dict(sequence="1" * 11),
            dict(release_version="2.9.9"), dict(release_version="2.8.0"), dict(installer_version="1.0.9"),
            dict(installer_version="1.1.0"), dict(installer_version="v1.2.0"), dict(release_version="2.10.00"),
            dict(release_version="latest"), dict(release_version="2.10.0+build"), dict(release_version="9999999.0.0"),
        ):
            with self.subTest(release=release):
                self.issue(release=release)
                self.check()
        for prior in (dict(last_sequence=42), dict(last_release_commit=REVISION),
                      dict(last_index_sha256=self.pins["expected-index-sha256"]), dict(last_installer_commit=INSTALLER),
                      dict(last_installer_sha256=sha(b"synthetic installer bytes"))):
            self.issue(checkpoint=prior)
            self.check()

    def test_expired_future_stale_and_revoked_credentials_never_fall_back(self):
        for section, changes in (
            ("release", dict(valid_from=self.now + 200)), ("release", dict(expires=self.now)),
            ("release", dict(expires=self.now + 10000)), ("release", dict(valid_from=self.now - 5000)),
            ("status", dict(valid_from=self.now + 200)), ("status", dict(expires=self.now)),
            ("status", dict(origin_status="revoked")), ("status", dict(approval_status="unknown")),
            ("status", dict(approval_status="revoked")), ("checkpoint", dict(anchor_status="revoked")),
            ("checkpoint", dict(anchor_valid_from=self.now + 100)),
            ("checkpoint", dict(anchor_expires=self.now)), ("checkpoint", dict(expires=self.now)),
            ("checkpoint", dict(observed=self.now + 200)), ("checkpoint", dict(observed="0")),
            ("checkpoint", dict(observed=self.now - 90000)), ("checkpoint", dict(expires=self.now + 86401)),
            ("checkpoint", dict(status_sha256=sha(b"stale"))),
        ):
            with self.subTest(section=section, changes=changes):
                self.issue(**{section: changes})
                self.check()

    def test_rotation_requires_new_pinned_status_next_epoch_and_distinct_roles(self):
        old = self.origin
        self.origin = Ed25519PrivateKey.generate()
        self.issue()
        self.check()
        for epoch in (2, 4, 5):
            self.issue(status=dict(epoch=epoch), release=dict(epoch=epoch))
            self.check(epoch == 4)
        self.issue(status=dict(epoch=4), release=dict(epoch=4), signers=(self.root_key, old, self.approval))
        self.check()
        self.issue(status=dict(epoch=4))
        self.check()
        self.approval = old
        self.issue(status=dict(epoch=4), release=dict(epoch=4))
        self.check()
        for shared in (self.origin, self.root_key):
            self.approval = shared
            self.issue(status=dict(epoch=4), release=dict(epoch=4))
            self.check()

    def test_retired_keys_cannot_return_in_either_role_after_multiple_rotations(self):
        first_origin, first_approval = self.origin, self.approval
        self.signer_history = [signer_ids(first_origin, first_approval)]
        self.issue(status=dict(epoch=1), release=dict(epoch=1))
        self.check(True)
        for epoch in (2, 3, 4):
            # One role can continue as long as it is never interrupted.
            if epoch != 3:
                self.origin = Ed25519PrivateKey.generate()
            if epoch != 2:
                self.approval = Ed25519PrivateKey.generate()
            self.issue(status=dict(epoch=epoch), release=dict(epoch=epoch))
            self.check(True)
            self.signer_history.append(signer_ids(self.origin, self.approval))
            self.issue(status=dict(epoch=epoch), release=dict(epoch=epoch))
            self.check(True)

        current = self.origin, self.approval
        for retired in (first_origin, first_approval):
            for role in range(2):
                with self.subTest(retired=sha(public(retired)), role=role):
                    pair = list(current)
                    pair[role] = retired
                    self.origin, self.approval = pair
                    # All three signatures, the current status pin and the
                    # requested next epoch agree. Retirement still prevails.
                    self.issue(status=dict(epoch=5), release=dict(epoch=5))
                    self.check()
                    self.issue(status=dict(epoch=5), release=dict(epoch=5, sequence=1),
                               checkpoint=dict(history="empty"))
                    self.check()
        self.origin, self.approval = Ed25519PrivateKey.generate(), Ed25519PrivateKey.generate()
        self.issue(status=dict(epoch=5), release=dict(epoch=5))
        self.check(True)

    def test_history_is_complete_canonical_and_consistent_from_epoch_one(self):
        first, middle, last = self.signer_history
        for changes in (
            dict(key_history="latest"), dict(previous_epoch=0), dict(previous_epoch="03"),
            dict(previous_epoch=2), dict(previous_epoch=4), dict(previous_epoch=9999999999),
            dict(signers_1=",".join(middle)), dict(signers_1=",".join(last)),
            dict(signers_2=",".join(first[::-1])), dict(signers_2=",".join([first[0]] * 2)),
            dict(signers_1=",".join([self.pins["expected-anchor-sha256"], first[1]])),
            dict(signers_2=",".join(["0" * 64, middle[1]])),
            dict(signers_1=",".join(first).upper()), dict(signers_1=first[0]),
            dict(signers_3=",".join(first)), dict(signers_4=",".join(last)),
        ):
            with self.subTest(changes=changes):
                self.issue(checkpoint=changes)
                self.check()
        for transform in (
            lambda data: data.replace(b"signers_1=", b"signers_0="),
            lambda data: data.replace(b"signers_2=", b"signers_1="),
            lambda data: data.replace(b"signers_2=", b"signers_3="),
            lambda data: data.replace(b"signers_2=" + ",".join(middle).encode() + b"\n", b""),
            lambda data: data[:data.index(b"key_history=")] + encoded([
                "previous_epoch=3", "previous_origin=" + last[0], "previous_approval=" + last[1],
            ]) + data[data.index(b"history=installed"):],
        ):
            self.issue(changes={"current": transform})
            self.check()

    def test_last_supported_epoch_has_no_implicit_history_reset(self):
        while len(self.signer_history) < 15:
            self.signer_history.append(signer_ids(Ed25519PrivateKey.generate(), Ed25519PrivateKey.generate()))
        self.origin, self.approval = Ed25519PrivateKey.generate(), Ed25519PrivateKey.generate()
        self.issue(status=dict(epoch=16), release=dict(epoch=16))
        self.check(True)
        self.signer_history.append(signer_ids(self.origin, self.approval))
        self.issue(status=dict(epoch=16), release=dict(epoch=16))
        self.assertLessEqual(self.members[0].stat().st_size, 4096)
        self.check(True)
        self.origin = Ed25519PrivateKey.generate()
        self.issue(status=dict(epoch=17), release=dict(epoch=17))
        self.check()
        self.signer_history.append(signer_ids(self.origin, self.approval))
        self.issue(status=dict(epoch=17), release=dict(epoch=17))
        self.check()

    def test_expiry_and_backwards_clock_after_reading_the_last_byte(self):
        with patch.object(sys, "path", [str(ROOT / "tools"), *sys.path]):
            import installer_release as verifier
        pins = verifier.Pins(VERIFIER, self.pins["expected-anchor-sha256"], self.pins["expected-checkpoint-sha256"],
                             self.pins["installation"], REVISION, INSTALLER, self.pins["expected-index-sha256"])
        for end in (self.now - 1, self.now + 1200):
            with patch.object(verifier.time, "time", side_effect=[self.now, end]):
                with self.assertRaises(verifier.Refused):
                    verifier.verify(io.BytesIO(self.stream()), pins)

    def test_signed_image_content_and_media_identities_are_measured(self):
        for image_args in (
            dict(architecture="arm64"), dict(config_size_delta=1), dict(layer_change=True),
            dict(roles=ROLES[:-1]), dict(roles=ROLES[::-1]), dict(roles=(*ROLES, "other")),
        ):
            with self.subTest(image_args=image_args):
                self.issue(image_args=image_args)
                self.check()
        for role in ROLES:
            for index in (0, 1):
                key = f"image.{role}"
                parts = images()[1][key].split(",")
                parts[index] = "sha256:" + "d" * 64
                self.issue(media={key: ",".join(parts)})
                self.check()
        for key, value in (("image.backend", "latest"), ("platform", "linux/arm64"),
                           ("release_version", "a" * 39), ("installer_version", "main"), ("index_sha256", "0" * 64)):
            self.issue(media={key: value})
            self.check()
        for transform in (lambda data: data[:-1], lambda data: data + b"x",
                          lambda data: data.replace(b"10240\n", b"9999999\n", 1)):
            self.issue(changes={"bundle": transform})
            self.check()

    def test_wire_limits_and_no_extra_arguments(self):
        valid = self.stream()
        for data in (b"", valid[:-1], valid + b"\x00", b"0\n", b"04096\n", b"4097\n", b"9" * 8192,
                     valid.rsplit(b"synthetic installer bytes", 1)[0][:-3] + b"8589934593\n"):
            self.check(data=data)
        self.check(extra=("--now", "1"))


class ReleaseLauncherTests(ReleaseFixture):
    """Use the actual stage, shell launcher and verifier. Only the engine is a stub."""

    def setUp(self):
        super().setUp()
        result = self.invoke(command="stage", **self.opts)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.stub_engine()

    def stub_engine(self, *, mismatch=False, change="", status="exited 0", bad_reply=False,
                    interrupted=False, foreign=False, wrong_owner=False):
        self.mock_podman()
        script = self.bin / "podman"
        base = script.read_text()
        # Insert before the existing mock's catch-all refusal.
        before, tail = base.rsplit("else\n  exit 86", 1)
        script.write_text(before + """
elif [[ $1 == container ]]; then
    root=${DOCKER_CONFIG%/*}
    id=""" + "1" * 64 + """
    marker=${root##*/}
    name=craftos-verify-${root##*.}
    case $2 in
        create)
            expected=(container create --pull=never --platform=linux/amd64 --network=none --read-only --cap-drop=ALL
                      --security-opt=no-new-privileges --pids-limit=64 --log-driver=none --no-healthcheck
                      --user=1654:1654 --interactive --name "$name" --label "org.craftos.verifier=$marker"
                      --cidfile "$root/cid" --http-proxy=false --image-volume=ignore --read-only-tmpfs=false
                      --entrypoint=/usr/bin/python3 """ + VERIFIER + """ -I -B /opt/craftos/verify.py)
            [[ $# -eq $(("${#expected[@]}" + 7)) ]] || exit 87
            for value in "${expected[@]}"; do [[ $1 == "$value" ]] || exit 88; shift; done
            """ + ("exit 124" if interrupted else ":") + """
            printf '%s' "$id" > "$root/cid"
            printf '%s\\n' "$@" > "$root/args"
            ;;
        ls)
            [[ $6 == --filter && $7 == "label=org.craftos.verifier=$marker" ]] || exit 93
            """ + (":" if foreign else 'echo "$id"') + """ ;;
        inspect)
            [[ $3 == --format && $5 == "$id" ]] || exit 89
            case $4 in
                *Mounts*) echo """ + ("0" * 64 if mismatch else VERIFIER) + """ "$marker" 0 ;;
                *State*) echo '""" + status + """' ;;
                *) echo "$name" """ + ("unrelated" if wrong_owner else '"$marker"') + """ ;;
            esac ;;
        start)
            [[ $3 == --attach && $4 == --interactive && $5 == "$id" ]] || exit 90
            mapfile -t args < "$root/args"
            """ + change + """
            """ + ("echo unexpected" if bad_reply else ":") + """
            exec """ + shlex.quote(sys.executable) + " -I -B " + shlex.quote(str(HELPER)) + """ "${args[@]}" ;;
        rm) [[ $3 == --force && $4 == --volumes && $5 == "$id" ]] || exit 91 ;;
        *) exit 92 ;;
    esac
else
  exit 86""" + tail)

    def rejected(self, **changes):
        result = self.verify(**changes)
        self.assertNotEqual(result.returncode, 0, result.stdout)
        self.assertEqual(result.stdout, "")
        self.assertTrue(result.stderr)

    def test_exact_verifier_no_host_runtime_or_source_and_all_inputs_unchanged(self):
        for folder in (self.backend, self.web, self.root / "candidate bundle"):
            shutil.rmtree(folder)
        self.opts["index"].unlink()
        for tool in ("bash", "uname", "realpath", "stat", "cmp", "sha256sum", "flock", "dd", "find",
                     "head", "mktemp", "timeout", "env", "mkdir", "rm", "cat"):
            (self.bin / tool).symlink_to(shutil.which(tool))
        before = self.snapshot()
        result = self.verify(env={**self.env, "PATH": str(self.bin)})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("Freigabesignatur", result.stdout)
        self.assertIn("Keine Installation", result.stdout)
        self.assertIn("Produktionsfreigabe", result.stdout)
        self.assertEqual(self.snapshot(), before)
        log = self.log.read_text()
        self.assertEqual(log.count("container start"), 1)
        self.assertEqual(log.count("container rm"), 1)
        for line in log.splitlines():
            if line.startswith("profile="):
                self.assertFalse(Path(line[8:]).exists())

    def test_same_media_keep_inventory_and_signature_verification_separate(self):
        archive = self.root / "backup"
        cards = self.root / "cards"
        archive.mkdir(mode=0o700)
        cards.mkdir(mode=0o700)
        backup = private(archive / SET, b"inert backup")
        for valid in (True, False):
            if not valid:
                # Replace the approval signature and regenerate the whole
                # inventory including its pin. This still cannot confer trust.
                self.issue(changes={"decision": lambda data: data[::-1]})
            manifest = self.members[5].read_bytes()
            card = private(cards / "pair.v1", record(dict(
                format="craftos-pair-inventory-v1", profile="candidate-only", installation=self.pins["installation"],
                engine="podman", https_port=self.pins["https-port"], backup_id=SET, snapshot_unix=SNAPSHOT,
                backup_sha256=sha(backup.read_bytes()), provenance_sha256=sha(self.members[6].read_bytes()),
                approval_sha256=sha(self.members[7].read_bytes()), manifest_sha256=sha(manifest),
            )) + manifest)
            argv = [str(INSTALL), "verify-pair", "--backup", str(backup), "--snapshot-unix", SNAPSHOT,
                    "--card", str(card), "--expected-card-sha256", sha(card.read_bytes())]
            for name in ("engine", "revision", "state-dir", "https-port", "installation", "expected-index-sha256",
                         "media-dir", "installer-revision"):
                argv.extend([f"--{name}", str(self.pins[name])])
            result = subprocess.run(argv, env=self.env, cwd=self.root, timeout=15, capture_output=True, text=True)
            self.assertEqual(result.returncode, 0)
            self.assertIn("Keine Herkunftsprüfung", result.stdout)
            self.assertEqual(self.verify().returncode, 0 if valid else 1)

    def test_rejects_missing_pins_aliases_and_tag_substitutions_before_engine(self):
        original = self.log.read_bytes()
        for option in self.pins:
            with self.subTest(option=option):
                self.rejected(**{option: None})
        for option in ("expected-checkpoint-sha256", "expected-anchor-sha256", "verifier-sha256"):
            self.rejected(**{option: "0" * 64})
        self.rejected(**{"verifier-sha256": "latest"})
        self.rejected(**{"trust-dir": self.media})
        self.rejected(**{"proof-dir": str(self.proof) + "/.."})
        self.rejected(extra=("--expected-anchor-sha256", self.pins["expected-anchor-sha256"]))
        self.rejected(extra=("--now", "1"))
        self.rejected(extra=("--allow-unsigned", "yes"))
        alias = self.root / "alias"
        alias.symlink_to(self.trust)
        self.rejected(**{"trust-dir": alias})
        self.assertEqual(self.log.read_bytes(), original)

    def test_changed_or_absent_input_never_repaired(self):
        paths = [*self.members, self.state / "candidate" / "installation.v1",
                 self.state / "candidate" / "backend" / self.backend_archive,
                 self.state / "candidate" / "web" / self.web_archive]
        for path in paths:
            with self.subTest(name=path.name):
                original = path.read_bytes()
                path.write_bytes(original[:-1] + bytes([original[-1] ^ 1]))
                before = self.snapshot()
                self.rejected()
                self.assertEqual(before, self.snapshot())
                path.unlink()
                self.rejected()
                self.assertFalse(path.exists())
                private(path, original)

    def test_private_bounded_regular_files_only_and_no_hidden_trust(self):
        original_log = self.log.read_bytes()
        for folder in (self.current, self.trust, self.media, self.proof):
            folder.chmod(0o750)
            self.rejected()
            folder.chmod(0o700)
            sidecar = private(folder / ".anchor.pub", public(self.root_key))
            self.rejected()
            sidecar.unlink()
        for path, cap in zip(self.members, (4096, 32, 4096, 64, 4096, 4096, 64, 64,
                                           *([1024**2] * 4), 8 * 1024**2, 8 * 1024**3), strict=True):
            with self.subTest(name=path.name):
                data = path.read_bytes()
                with path.open("wb") as stream:
                    stream.truncate(cap + 1)
                self.rejected()
                private(path, data)
        for path in (self.members[0], self.members[1], self.members[4], self.members[-1]):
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
        self.assertEqual(self.log.read_bytes(), original_log)

    def test_wrong_effective_image_never_started_and_bad_replies_or_exit_always_fail(self):
        self.stub_engine(mismatch=True)
        self.rejected()
        self.assertNotIn("container start", self.log.read_text())
        self.stub_engine(status="exited 1")
        self.rejected()
        self.stub_engine(bad_reply=True)
        self.rejected()
        self.assertEqual(self.log.read_text().count("container rm"), 3)

    def test_interrupted_create_is_reconciled_without_touching_unrelated_resources(self):
        self.stub_engine(interrupted=True, foreign=True)
        self.rejected()
        self.assertNotIn("container rm", self.log.read_text())
        self.stub_engine(interrupted=True)
        self.rejected()
        log = self.log.read_text()
        self.assertNotIn("container start", log)
        self.assertEqual(log.count("container ls"), 2)
        self.assertEqual(log.count("container rm"), 1)

    def test_returned_id_with_foreign_marker_is_never_removed(self):
        self.stub_engine(interrupted=True, wrong_owner=True)
        self.log.write_bytes(b"")
        result = self.verify()
        self.assertEqual(result.returncode, 1)
        self.assertEqual(result.stdout, "")
        self.assertIn("nicht sicher bereinigt", result.stderr)
        log = self.log.read_text()
        self.assertIn("container ls", log)
        self.assertIn("container inspect", log)
        self.assertNotIn("container rm", log)
        self.assertNotIn("container start", log)
        # The launcher preserves its private client profile on an uncertain
        # outcome. This test owns only the two empty mock profile entries.
        profiles = {line[8:] for line in log.splitlines() if line.startswith("profile=")}
        self.assertEqual(len(profiles), 1)
        scratch = Path(profiles.pop())
        self.assertRegex(str(scratch), r"^/tmp/craftos-install-check\.[a-zA-Z0-9]{10}$")
        self.assertEqual(scratch.resolve(strict=True), scratch)
        self.assertEqual(scratch.stat().st_uid, os.geteuid())
        self.assertEqual((scratch / "auth.json").read_bytes(), b"{}\n")
        (scratch / "docker").rmdir()
        (scratch / "auth.json").unlink()
        scratch.rmdir()

    def test_lock_and_late_changes_to_checkpoint_and_stage_stop_verification(self):
        descriptor = os.open(self.state, os.O_RDONLY)
        try:
            fcntl.flock(descriptor, fcntl.LOCK_EX | fcntl.LOCK_NB)
            self.rejected()
        finally:
            os.close(descriptor)
        for path in (self.members[0], self.state / "candidate" / "installation.v1"):
            original = path.read_bytes()
            self.stub_engine(change=f"printf x >> {shlex.quote(str(path))}")
            self.rejected()
            self.assertEqual(path.read_bytes(), original + b"x")
            path.write_bytes(original)


if __name__ == "__main__":
    if not os.geteuid() or os.uname().sysname != "Linux" or os.uname().machine != "x86_64":
        sys.exit("Non-root Linux amd64 test environment required")
    unittest.main()
