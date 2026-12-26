"""Opt-in QA of the public CLI with a separately provisioned local verifier."""
import argparse
import os
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from test_installer_release import Ed25519PrivateKey, REVISION, ReleaseFixture, encoded, private, sha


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


def exercise(case, engine, verifier):
    # Do not place the project-test engine stub on PATH.
    case.env["PATH"] = os.environ["PATH"]
    case.pins.update({"engine": engine, "verifier-sha256": verifier})
    transferred_stage(case)

    def check(label, *, valid=False):
        before = case.snapshot()
        result = case.verify(deadline=480)
        if result.returncode != (0 if valid else 1) or case.snapshot() != before or case.log.exists():
            raise SystemExit(f"Unexpected result or change during {label}")
        if valid:
            if "Freigabesignatur" not in result.stdout or result.stderr:
                raise SystemExit("Missing verification result")
        elif result.stdout or not result.stderr:
            raise SystemExit("Ambiguous refusal")
        print(f"{engine} verify-release {label}: exit {result.returncode}, inputs unchanged", flush=True)

    def corrupt(data):
        return data[:-1] + bytes([data[-1] ^ 1])

    case.issue(checkpoint=dict(history="empty"), release=dict(sequence=1))
    check("first package", valid=True)
    case.pins["verifier-sha256"] = sha(b"absent synthetic test image")
    case.issue()
    check("unavailable verifier")
    case.pins["verifier-sha256"] = verifier
    case.issue(installer=b"synthetic\n" * 250000)
    check("streamed installer", valid=True)
    old_pin = case.pins["expected-checkpoint-sha256"]
    case.issue()
    case.pins["expected-checkpoint-sha256"] = old_pin
    check("stale pin")
    case.issue()
    case.members[1].unlink()
    check("absent anchor")
    for field in ("authority", "proof", "decision"):
        case.issue(changes={field: corrupt})
        check(f"invalid {field} signature")
    case.issue(signers=(case.root_key, Ed25519PrivateKey.generate(), case.approval))
    check("wrong origin key")
    for label, kwargs in (
        ("wrong commit", dict(release=dict(release_commit="c" * 40))),
        ("wrong platform", dict(image_args=dict(architecture="arm64"))),
        ("wrong config", dict(image_args=dict(config_size_delta=1))),
        ("changed layer", dict(image_args=dict(layer_change=True))),
        ("old sequence", dict(release=dict(sequence=40))),
        ("replay", dict(checkpoint=dict(last_sequence=42))),
        ("expired release", dict(release=dict(expires=case.now))),
        ("expired checkpoint", dict(checkpoint=dict(expires=case.now))),
        ("revoked key", dict(status=dict(approval_status="revoked"))),
    ):
        case.issue(**kwargs)
        check(label)
    case.issue()
    (case.proof / "sbom.evidence").write_bytes(b"other synthetic report")
    check("different evidence")
    case.origin = Ed25519PrivateKey.generate()
    case.issue()
    check("silent replacement")
    case.issue(status=dict(epoch=4), release=dict(epoch=4))
    check("authorised rotation", valid=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--engine", choices=("docker", "podman"), required=True)
    parser.add_argument("--verifier-sha256", required=True)
    options = parser.parse_args()
    if not re.fullmatch(r"[a-f0-9]{64}", options.verifier_sha256) or not os.geteuid():
        sys.exit("Independent verifier image ID and non-root user required")
    fixture = ReleaseFixture()
    try:
        fixture.setUp()
        exercise(fixture, options.engine, options.verifier_sha256)
    finally:
        if not fixture.doCleanups():
            sys.exit("Fixture cleanup failed")
