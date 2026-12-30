"""DEV/CI only. Compare two inert Bash preflights, never issue a start permit."""

from dataclasses import dataclass
import fcntl
import os
import shlex
import subprocess

from tools import installer_state_plan as layout


@dataclass(frozen=True)
class Expectation:
    installation: str
    engine: str
    port: str
    revision: str
    digest: str

    def pins(self):
        return {"installation": self.installation, "engine": self.engine,
                "https-port": self.port, "revision": self.revision,
                "expected-index-sha256": self.digest}


def _snapshot(stage, revision):
    # Bash checks contents and private modes. Bridge the gaps between its
    # separate calls, including byte-identical replacement of installation.v1.
    candidate = stage / "candidate"
    stamps = []
    for path, names in (
        (stage, ("candidate",)),
        (candidate, ("installation.v1", "candidate.index", "backend", "web")),
        (candidate / "backend", ("BUILD-INFO.txt", "SHA256SUMS", f"craftos-backend-linux-amd64-{revision}.oci.tar")),
        (candidate / "web", ("BUILD-INFO.txt", "SHA256SUMS", f"craftos-web-{revision}.tar.gz")),
    ):
        with layout.directory(str(path)) as fd:
            stamps.append(layout.private_directory(fd))
            if set(os.listdir(fd)) != set(names):
                layout.fail()
            stamps.extend(layout.identity(os.stat(name, dir_fd=fd, follow_symlinks=False)) for name in names)
    return stamps


def _compare(output, plan):
    """Compare only the fields actually displayed by plan. No shell evaluation."""
    title = "Installationsplan (Kandidat, nicht ausführbar, noch nicht installiert)"
    if output.count(title) != 1:
        layout.fail()
    body = output.partition(title + "\n")[2]
    lines, separator, footer = body.partition("\nKein Zustand, keine Secrets, Container, Volumes oder Netzwerke angelegt.\n")
    lines = lines.splitlines()
    prefix = "Privater leerer Zustandsordner (Shell-escaped Anzeige): "
    if (not separator or len(lines) < 5 or not lines[4].startswith(prefix)
            or shlex.split(lines[4][len(prefix):]) != [plan["stateDir"]]):
        layout.fail()
    release, net, https, db = (plan[key] for key in ("releaseExpectation", "network", "https", "database"))
    pg, migrator, host = plan["services"]
    data, keys = plan["volumes"]
    bootstrap, = pg["initializationOnlyMounts"]
    _, cert, key = pg["mounts"]
    migration, ca = migrator["mounts"]
    runtime, host_ca, tls, tls_key, _ = host["mounts"]
    labels = "; ".join(f"{k}={v}" for k, v in net["labels"].items())
    if lines != [
        f"Installations-ID: {plan['installation']}",
        f"Engine (lokal beobachtet): {plan['engine']}",
        f"Revision: {release['revision']}",
        f"Erwarteter Index-SHA256: {release['candidateIndexSha256']}",
        lines[4],
        "Mindestfreiraum: 1 MiB",
        "Vorgesehene Ressourcen (Namen/Labels nicht in der Engine überprüft):",
        f"  Privates Netzwerk: {net['name']}; DB-DNS: {net['databaseAlias']}; Egress-Isolation noch zu bestätigen.",
        f"  Dienste: {pg['name']}, {migrator['name']}, {host['name']}",
        f"  Persistente Volumes: {data['name']} -> {data['target']}",
        f"                       {keys['name']} -> {keys['target']}",
        f"  Labels: {labels}",
        f"  HTTPS: {https['bindAddress']}:{https['hostPort']} -> {https['containerPort']} "
        "(direkt, keine öffentliche Bindung); DB/Migrator ohne Host-Port.",
        "Vorgesehene getrennte Konfiguration (relative Pfade, noch nicht angelegt):",
        f"  PostgreSQL: {cert['source']}, {key['source']};",
        f"              {bootstrap['source']} nur bei Initialisierung.",
        f"  Migrator ({migrator['identity']}): {migration['source']}, eigene Lesefreigabe",
        f"                        und {ca['source']}; einmaliger Betreiberlauf.",
        f"  Host ({host['identity']}): {runtime['source']}, {host_ca['source']},",
        f"                    {tls['source']}, {tls_key['source']}; eigenes",
        "                    persistentes Identitätsschlüssel-Volume.",
        f"  DB-Verbindung: {db['host']}:{db['port']}/{db['database']} mit {db['sslMode']}, passendem DNS-Zertifikat",
        "                 und expliziter CA. Keine zusätzlichen Laufzeitrechte.",
    ]:
        layout.fail()
    if "Plan erstellt – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe." not in footer.splitlines():
        layout.fail()


def check(stage, target, expected, invoke):
    """Fixture callback only. Observe a moment in time, not a durable reservation."""
    try:
        if stage == target or stage in target.parents or target in stage.parents:
            layout.fail()
        plan = layout.expected_plan(str(target), expected.installation, expected.engine,
                                    expected.revision, expected.digest, expected.port)
        candidate = stage / "candidate"
        with layout.directory(str(target)) as fd:
            initial = layout.private_directory(fd)
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            if initial != layout.empty_state(str(target)):
                layout.fail()
            before = _snapshot(stage, expected.revision)
            verify = {**expected.pins(), "state-dir": stage}
            if invoke("verify-stage", verify).returncode:
                layout.fail()
            # verify-stage locks the stage itself. Hold its cooperative lock
            # during the intervening plan, which only inspects the input files.
            with layout.directory(str(stage)) as source:
                fcntl.flock(source, fcntl.LOCK_EX | fcntl.LOCK_NB)
                if layout.private_directory(source) != before[0]:
                    layout.fail()
                result = invoke("plan", {
                    **expected.pins(), "state-dir": target, "min-free-mib": 1,
                    "backend-dir": candidate / "backend", "web-dir": candidate / "web",
                    "index": candidate / "candidate.index",
                })
            if result.returncode or invoke("verify-stage", verify).returncode:
                layout.fail()
            _compare(result.stdout, plan)
            if before != _snapshot(stage, expected.revision) or initial != layout.empty_state(str(target)):
                layout.fail()
    except (OSError, ValueError, subprocess.SubprocessError):
        # Never surface captured output, fixture paths or exception arguments.
        raise layout.PlanError("Synthetic staged plan refused.") from None
