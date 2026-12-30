"""Offline pre-start comparisons only. No engine, release package or keys."""
from dataclasses import fields, replace
import hashlib
import json
import tarfile
import unittest

from tools.installer_verifier import Pins, compare


def sha(data):
    return hashlib.sha256(data).hexdigest()


def record(**data):
    return json.dumps(data, sort_keys=True, separators=(",", ":")).encode("ascii")


def layer(name, content):
    # Independent USTAR fixture, no executable runtime.
    item = tarfile.TarInfo(name)
    item.size, item.mode = len(content), 0o444
    return (item.tobuf(tarfile.USTAR_FORMAT) + content).ljust(10240, b"\0")


class VerifierTests(unittest.TestCase):
    def setUp(self):
        launcher, source, evidence = b"synthetic launcher", b"# synthetic verifier", b"test build record"
        base = layer("fixture", b"inert")
        upper = layer("opt/craftos/verify.py", source)
        layers = [dict(mediaType="application/vnd.oci.image.layer.v1.tar",
                       size=len(data), digest="sha256:" + sha(data)) for data in (base, upper)]
        config = record(architecture="amd64", os="linux",
                        config={"User": "1654:1654", "Env": ["CRYPTOGRAPHY_OPENSSL_NO_LEGACY=1"]},
                        rootfs=dict(type="layers", diff_ids=[d["digest"] for d in layers]))
        image = "sha256:" + sha(config)
        manifest = record(schemaVersion=2, mediaType="application/vnd.oci.image.manifest.v1+json",
                          config=dict(mediaType="application/vnd.oci.image.config.v1+json",
                                      digest=image, size=len(config)), layers=layers)
        provenance = record(profile="craftos-synthetic-verifier-v1", platform="linux/amd64",
                            config=sha(config), manifest=sha(manifest), runtime=sha(base),
                            launcher=sha(launcher), verifier=sha(source), evidence=sha(evidence))
        # Freeze the independent expectations before changing any observed bytes.
        self.pins = p = Pins("podman", sha(config), sha(manifest), sha(base), sha(source),
                             sha(launcher), sha(provenance), "a" * 64, "b" * 64,
                             "09f34ea9-9508-45e8-946f-f5ffbf8f6df5", "c" * 40, "d" * 40, "e" * 64)
        self.report = dict(engine="podman", local=True, rootless=True, proxy=False, env=["CRYPTOGRAPHY_OPENSSL_NO_LEGACY=1"],
                           ports=[], platform="linux/amd64", image=image, manifest="sha256:" + p.manifest,
                           pull="never", network="none", user="1654:1654", privileged=False,
                           noNewPrivileges=True, readOnly=True, mounts=[], devices=[], capabilities=[],
                           pids=64, log="none", healthcheck=False, stdin=True,
                           argv=["/usr/bin/python3", "-I", "-B", "/opt/craftos/verify.py", p.config,
                                 p.anchor, p.checkpoint, p.installation, p.release, p.installer, p.index])
        self.local = dict(launcher=launcher, verifier=source, runtime=base, config=config, manifest=manifest,
                          provenance=provenance, evidence=evidence, observation=record(**self.report))

    def deny(self, pins=None, **changes):
        with self.assertRaisesRegex(ValueError, "^Verifier identity comparison refused$"):
            compare(pins or self.pins, **(self.local | changes))

    def test_both_profiles_only_compare(self):
        self.assertIsNone(compare(self.pins, **self.local))
        docker = self.report | {"engine": "docker"}
        del docker["rootless"]
        self.assertIsNone(compare(replace(self.pins, engine="docker"),
                                  **(self.local | {"observation": record(**docker)})))

    def test_every_input_and_independent_pin_is_required(self):
        for name, data in self.local.items():
            for value in (None, b"", bytearray(data), data + b"x", bytes(1024**2 + 1)):
                with self.subTest(name=name):
                    self.deny(**{name: value})
        for field in fields(Pins):
            value = getattr(self.pins, field.name)
            for other in (None, "", "0" * len(value), "f" * len(value)):
                with self.subTest(pin=field.name):
                    self.deny(replace(self.pins, **{field.name: other}))

    def test_repinned_metadata_must_match_the_measured_layers_and_sources(self):
        for key, before, after in (
            ("config", b"amd64", b"arm64"), ("config", b"1654:1654", b"0:0"),
            ("config", b"NO_LEGACY=1", b"NO_LEGACY=0"),
            ("manifest", b'"size":10240', b'"size":10239'),
            ("manifest", b"manifest.v1", b"index.v1"),
            ("provenance", b"linux/amd64", b"linux/arm64"),
            ("verifier", b"synthetic", b"other"), ("launcher", b"synthetic", b"other"),
            ("runtime", b"inert", b"other"),
        ):
            data = self.local[key].replace(before, after)
            self.assertNotEqual(data, self.local[key])
            self.deny(replace(self.pins, **{key: sha(data)}), **{key: data})

    def test_effective_controls_and_exact_arguments(self):
        for key, value in dict(engine="docker", local=False, rootless=False, proxy=True,
                               env=["X=1"], ports=[443], image="latest", manifest="sha256:" + "f" * 64,
                               platform="linux/arm64", pull="missing", network="host", user="0:0",
                               privileged=True, noNewPrivileges=False, readOnly=False, mounts=["engine.sock"],
                               devices=["device"], capabilities=["SYS_ADMIN"], pids=65, log="json-file",
                               healthcheck=True, stdin=False, extra=True).items():
            with self.subTest(control=key):
                self.deny(observation=record(**(self.report | {key: value})))
        for i in range(len(self.report["argv"])):
            argv = self.report["argv"].copy()
            argv[i] = "replacement"
            self.deny(observation=record(**(self.report | {"argv": argv})))
        for key in self.report:
            incomplete = self.report.copy()
            del incomplete[key]
            self.deny(observation=record(**incomplete))

    def test_matching_malformed_request_is_still_refused(self):
        for i, name in enumerate(("anchor", "checkpoint", "installation", "release", "installer", "index"), 5):
            value = "0" * len(getattr(self.pins, name))
            argv = self.report["argv"].copy()
            argv[i] = value
            self.deny(replace(self.pins, **{name: value}), observation=record(**(self.report | {"argv": argv})))
