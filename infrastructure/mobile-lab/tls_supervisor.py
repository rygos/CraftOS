"""Unregistered, synthetic-only backend supervisor. Importing is inert.

No executable entry point: only a later reviewed run-owned integrator may
call prepare, public_ca or serve. No product Host, database, app or trust
configuration. Private fixture files belong solely to the disposable backend.
"""
import os
import stat
import subprocess
import threading
import time

import tls_channel
import tls_identity

OWNER = (1654, 1654)
PARENT = "/home/mobile/qa-private"
DOTNET = "/usr/share/dotnet/dotnet"
DLL = "/app/https-probe/CraftOS.MobileLab.HttpsProbe.dll"
START_SECONDS = 12
STOP_SECONDS = 5


class SupervisorError(ValueError):
    """Fixed diagnostics; never include private paths, inputs or key material."""


def _identity(run):
    if (os.geteuid(), os.getegid()) != OWNER:
        raise SupervisorError("Exact unprivileged backend required")
    try:
        tls_identity.hostname(run)
    except tls_identity.FixtureError:
        raise SupervisorError("Invalid run identity") from None


def prepare(run):
    """Create one fresh private fixture; return only independently retained pin."""
    _identity(run)
    try:
        # Fixed unique run directory; existing helper uses no-follow/exclusive.
        pin = tls_identity.write_fixture(PARENT, run)
        tls_identity.verify_fixture(PARENT, run, pin)
        return pin
    except (OSError, tls_identity.FixtureError):
        raise SupervisorError("Private fixture preparation failed") from None


def public_ca(run, expected_pin):
    """Export only already-verified public CA bytes; never rederive expected pin."""
    _identity(run)
    try:
        return tls_identity._read_verified_fixture(PARENT, run, expected_pin)[0]
    except (OSError, tls_identity.FixtureError):
        raise SupervisorError("Public CA verification failed") from None


def _fixed_binary(path, executable):
    # Fixed paths only, no symlinks or writable image executable/assembly.
    absolute = {
        DOTNET: ("/usr", "/usr/share", "/usr/share/dotnet"),
        DLL: ("/app", "/app/https-probe"),
    }
    if path not in absolute:
        raise SupervisorError("Unexpected synthetic backend binary")
    for parent in absolute[path]:
        observed = os.stat(parent, follow_symlinks=False)
        if not stat.S_ISDIR(observed.st_mode) or observed.st_uid != 0 or observed.st_mode & 0o022:
            raise SupervisorError("Invalid immutable backend image path")
    observed = os.stat(path, follow_symlinks=False)
    if (not stat.S_ISREG(observed.st_mode) or observed.st_uid != 0
            or observed.st_mode & 0o022 or (executable and not observed.st_mode & 0o111)):
        raise SupervisorError("Invalid immutable backend image binary")


def _spawn(run):
    _fixed_binary(DOTNET, True)
    _fixed_binary(DLL, False)
    return subprocess.Popen(
        [DOTNET, DLL], cwd="/app/https-probe",
        env={"PATH": "/usr/bin:/bin", "DOTNET_ROOT": "/usr/share/dotnet",
             "HOME": "/home/mobile", "CRAFTOS_QA_RUN": run,
             "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1",
             "DOTNET_EnableDiagnostics": "0"},
        stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
        close_fds=True, shell=False,
    )


def _listener_state():
    # A missing fixed listener may occur during startup; any other listener
    # or namespace is an immediate refusal rather than a retry.
    if tls_channel.socket.if_nameindex() != [(1, "lo")]:
        raise SupervisorError("Unexpected backend namespace")
    v4 = tls_channel.listeners(tls_channel.read_table(False), 8)
    v6 = tls_channel.listeners(tls_channel.read_table(True), 32)
    tls_channel.empty_udp(tls_channel.read_table(False, udp=True))
    tls_channel.empty_udp(tls_channel.read_table(True, udp=True))
    if v6 or v4 not in ([], [tls_channel.TARGET_HEX]):
        raise SupervisorError("Unexpected backend listener")
    return bool(v4)


def _ready(child, stop):
    deadline = time.monotonic() + START_SECONDS
    while True:
        if stop.is_set() or child.poll() is not None or time.monotonic() >= deadline:
            raise SupervisorError("Synthetic backend did not become ready")
        if _listener_state():
            # Relay independently verifies exact namespace, leaf and private CA
            # via its existing fixed TLS handshake before creating channel.sock.
            return
        stop.wait(.1)


def _stop_child(child):
    if child.poll() is None:
        child.terminate()
        try:
            child.wait(timeout=STOP_SECONDS)
        except subprocess.TimeoutExpired:
            child.kill()
            child.wait(timeout=STOP_SECONDS)
    if child.poll() is None:
        raise SupervisorError("Synthetic child cleanup could not be verified")


def _claim_start(run):
    # Exclusive one-use marker outside the verified three-file fixture.
    # Retain it even on failure; only own container destruction removes it.
    with tls_identity._directory(PARENT) as parent:
        fd = os.open(".started-" + run, os.O_WRONLY | os.O_CREAT |
                     os.O_EXCL | os.O_NOFOLLOW, 0o600, dir_fd=parent)
        try:
            observed = os.fstat(fd)
            if (not stat.S_ISREG(observed.st_mode) or observed.st_uid != OWNER[0]
                    or observed.st_gid != OWNER[1] or stat.S_IMODE(observed.st_mode) != 0o600
                    or observed.st_nlink != 1):
                raise SupervisorError("Invalid one-use start marker")
        finally:
            os.close(fd)


def serve(run, expected_pin, stop):
    """Explicit later-owned invocation only; run once, never auto-restart.

    The caller must enforce exclusively owned disposable process/container,
    fresh run, exact mounts, actual net-none and no previously used channel.
    A failure leaves only the own disposable backend for scoped destruction.
    """
    _identity(run)
    if not isinstance(stop, threading.Event) or stop.is_set():
        raise SupervisorError("Fresh explicit stop event required")
    child = None
    monitor = None
    monitoring_done = threading.Event()
    child_exited = threading.Event()
    try:
        _claim_start(run)
        bundle = tls_identity._read_verified_fixture(PARENT, run, expected_pin)
        # No pre-existing listener, no fallback on unknown networking.
        if _listener_state():
            raise SupervisorError("Backend listener already exists")
        child = _spawn(run)
        _ready(child, stop)

        def watch():
            while not monitoring_done.wait(.1):
                if child.poll() is not None:
                    child_exited.set()
                    stop.set()
                    return

        monitor = threading.Thread(target=watch, daemon=True)
        monitor.start()
        count = tls_channel.serve_verified(run, bundle, expected_pin, stop)
        if child_exited.is_set() or child.poll() is not None:
            raise SupervisorError("Synthetic backend stopped unexpectedly")
        return count
    except (OSError, ValueError, subprocess.SubprocessError):
        raise SupervisorError("Synthetic backend lifecycle failed") from None
    finally:
        monitoring_done.set()
        if monitor is not None:
            monitor.join(timeout=STOP_SECONDS)
        if child is not None:
            try:
                _stop_child(child)
            except (OSError, subprocess.SubprocessError):
                raise SupervisorError("Synthetic child cleanup failed") from None
        if monitor is not None and monitor.is_alive():
            raise SupervisorError("Synthetic monitor cleanup failed")
