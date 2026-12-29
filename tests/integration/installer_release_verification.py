"""Opt-in QA of the public CLI with a separately provisioned local verifier."""
import argparse
import os
from pathlib import Path
import re
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
from test_installer_release import (
    Ed25519PrivateKey, INSTALLER, INVALID_POINTS, REVISION, ReleaseFixture, encoded, private, public, sha, signer_ids,
)

ACCEPTED = ("Synthetische Herkunfts- und Freigabesignatur sowie Paketbytes geprüft.\n"
            "Keine Installation, keine Restore-, Feldtest- oder Produktionsfreigabe.\n")
BLOCKED = "CraftOS: Offline-Prüfung gesperrt. Prüfcontainer, Signaturen, Prüfstand und Paket prüfen.\n"
PIN_MISMATCH = "CraftOS: Prüfstand, Prüfprogramm oder Vertrauensanker weicht vom unabhängigen Soll ab.\n"
INCOMPLETE = "CraftOS: Getrennte private Prüfbestände unvollständig oder ungeeignet.\n"


class NativeFixture(ReleaseFixture):
    def mock_podman(self):
        # Never create a substitute in a native run.
        pass

    def setUp(self):
        # A transferred receipt requires a recorded port, no live socket.
        super().setUp(port=18443)


def transferred_stage(case):
    # Model the receiving host, using the real index generator's six inputs.
    # No assertions about the engine that originally staged the files.
    stage = case.state / "candidate"
    stage.mkdir(mode=0o700)
    for folder in ("backend", "web"):
        (stage / folder).mkdir(mode=0o700)
        for file in (case.root / "candidate bundle" / folder).iterdir():
            private(stage / folder / file.name, file.read_bytes())
    private(stage / "candidate.index", case.opts["index"].read_bytes())
    private(stage / "installation.v1", encoded([
        "format=craftos-install-stage-v1", "profile=candidate-only", "platform=linux/amd64",
        "installation=" + case.pins["installation"], "engine=" + case.pins["engine"],
        "https_port=" + str(case.pins["https-port"]), "revision=" + REVISION,
        "index_sha256=" + case.pins["expected-index-sha256"],
    ]))


def exercise(case, engine, verifier, *, path=None, check_active=None, observe=None):
    case.env = {"PATH": path or os.environ["PATH"], "HOME": os.environ["HOME"], "LC_ALL": "C"}
    case.pins.update({"engine": engine, "verifier-sha256": verifier})
    transferred_stage(case)
    deadline = time.monotonic() + 300

    def check(label, *, valid=False, error=BLOCKED, started=True):
        if check_active is not None:
            check_active()
        before = case.snapshot()
        remaining = int(deadline - time.monotonic())
        if remaining < 1:
            raise SystemExit("Native test time limit")
        # The separate attach timeout can consume 182 s before Bash runs
        # its EXIT trap. Allow for that wait and the bounded cleanup calls.
        result = case.verify(deadline=remaining, grace=300)
        expected = (0, ACCEPTED, "") if valid else (1, "", error)
        if observe is not None:
            observe(expected[0] if started else None)
        if (case.snapshot() != before or case.log.exists() or time.monotonic() > deadline
                or (result.returncode, result.stdout, result.stderr) != expected):
            raise SystemExit(f"Unexpected result or change during {label}")
        print(f"{engine} verify-release {label}: exit {result.returncode}, inputs unchanged", flush=True)

    def corrupt(data):
        return data[:-1] + bytes([data[-1] ^ 1])

    case.issue(checkpoint=dict(history="empty"), release=dict(sequence=1))
    check("first package", valid=True)
    case.pins["verifier-sha256"] = sha(b"absent synthetic test image")
    case.issue()
    check("unavailable verifier", started=False)
    case.pins["verifier-sha256"] = verifier
    case.issue(installer=b"synthetic\n" * 250000)
    check("streamed installer", valid=True)
    old_pin = case.pins["expected-checkpoint-sha256"]
    case.issue()
    case.pins["expected-checkpoint-sha256"] = old_pin
    check("stale pin", error=PIN_MISMATCH, started=False)
    case.issue()
    case.members[1].unlink()
    check("absent anchor", error=INCOMPLETE, started=False)
    for field in ("authority", "proof", "decision"):
        case.issue(changes={field: corrupt})
        check(f"invalid {field} signature")
    case.issue(signers=(case.root_key, Ed25519PrivateKey.generate(), case.approval))
    check("wrong origin key")
    case.issue(signers=(case.root_key, case.origin, case.origin))
    check("wrong approval key")
    case.issue(signers=(Ed25519PrivateKey.generate(), case.origin, case.approval))
    check("wrong authority key")
    for label, kwargs in (
        ("wrong commit", dict(release=dict(release_commit="c" * 40))),
        ("signed tag", dict(release=dict(installer_commit="latest"))),
        ("signed branch", dict(release=dict(release_commit="refs/heads/main"))),
        ("signed alternate scope", dict(release=dict(profile="production"))),
        ("wrong approval key ID", dict(release=dict(approval_sha256=sha(b"unknown")))),
        ("signed reordered statement", dict(changes={"release": lambda raw: raw.replace(
            b"repository=rygos/CraftOS\nchannel=synthetic\n", b"channel=synthetic\nrepository=rygos/CraftOS\n")})),
        ("wrong platform", dict(image_args=dict(architecture="arm64"))),
        ("wrong config", dict(image_args=dict(config_size_delta=1))),
        ("changed layer", dict(image_args=dict(layer_change=True))),
        ("old sequence", dict(release=dict(sequence=40))),
        ("replay", dict(checkpoint=dict(last_sequence=42))),
        ("release downgrade", dict(release=dict(release_version="2.9.8"))),
        ("release version reused", dict(release=dict(release_version="2.9.9"))),
        ("installer downgrade", dict(release=dict(installer_version="1.0.0"))),
        ("expired release", dict(release=dict(expires=case.now))),
        ("expired checkpoint", dict(checkpoint=dict(expires=case.now))),
        ("revoked anchor", dict(checkpoint=dict(anchor_status="revoked"))),
        ("revoked key", dict(status=dict(approval_status="revoked"))),
        ("incomplete signer history", dict(checkpoint=dict(previous_epoch=2))),
    ):
        case.issue(**kwargs)
        check(label)
    case.issue()
    (case.proof / "sbom.evidence").write_bytes(b"other synthetic report")
    check("different evidence")
    unchanged = dict(last_installer_version="1.2.0", last_installer_commit=INSTALLER,
                     last_installer_sha256=sha(b"synthetic installer bytes"))
    case.issue(checkpoint=unchanged)
    check("unchanged installer", valid=True)
    check("same pending check repeated", valid=True)
    case.issue(checkpoint=unchanged, installer=b"same version other installer")
    check("installer byte replacement")
    for seconds in (86400, 86401):
        case.issue(status=dict(expires=case.now + 86400), checkpoint=dict(expires=case.now - 60 + seconds))
        check(f"freshness {seconds} seconds", valid=seconds == 86400)

    original = public(case.root_key), public(case.origin), public(case.approval)
    for label, raw in INVALID_POINTS.items():
        for i, role in enumerate(("anchor", "origin", "approval")):
            keys = list(original)
            keys[i] = raw
            case.pins["expected-anchor-sha256"] = sha(keys[0])
            case.signer_history[-1] = sha(keys[1]), sha(keys[2])
            case.issue(public_keys=keys)
            check(f"{role} {label} point")
    case.pins["expected-anchor-sha256"] = sha(original[0])
    case.signer_history[-1] = signer_ids(case.origin, case.approval)

    old_origin, old_approval = case.origin, case.approval
    case.origin, case.approval = old_approval, old_origin
    case.issue(status=dict(epoch=4), release=dict(epoch=4))
    check("swap of signer roles on rotation")
    case.approval = old_approval
    case.origin = Ed25519PrivateKey.generate()
    case.issue()
    check("silent replacement")
    case.issue(status=dict(epoch=4), release=dict(epoch=4))
    check("authorised rotation", valid=True)
    case.signer_history.append(signer_ids(case.origin, case.approval))
    case.approval = Ed25519PrivateKey.generate()
    case.issue(status=dict(epoch=5), release=dict(epoch=5))
    check("second authorised rotation", valid=True)
    case.signer_history.append(signer_ids(case.origin, case.approval))
    current = case.origin, case.approval
    for i, (origin, approval) in enumerate(((old_origin, current[1]), (current[0], old_origin),
                                           (old_approval, current[1]), (current[0], old_approval)), 1):
        case.origin, case.approval = origin, approval
        case.issue(status=dict(epoch=6), release=dict(epoch=6))
        check(f"retired signer reintroduced {i}")
    case.origin, case.approval = Ed25519PrivateKey.generate(), Ed25519PrivateKey.generate()
    case.issue(status=dict(epoch=6), release=dict(epoch=6))
    check("two new signers after refusals", valid=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--engine", choices=("docker", "podman"), required=True)
    parser.add_argument("--verifier-sha256", required=True)
    options = parser.parse_args()
    if not re.fullmatch(r"[a-f0-9]{64}", options.verifier_sha256) or not os.geteuid():
        sys.exit("Independent verifier image ID and non-root user required")
    fixture = NativeFixture()
    try:
        fixture.setUp()
        exercise(fixture, options.engine, options.verifier_sha256)
    finally:
        if not fixture.doCleanups():
            sys.exit("Fixture cleanup failed")
