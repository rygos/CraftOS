"""Disposable debug installs only. The wrapping key lives in this driver between launches."""
from contextlib import contextmanager
import errno
import os
from pathlib import Path
import re
import secrets
import shlex
import stat
import subprocess
import sys
import tempfile
import time

from mobile_sqlcipher_runtime import ADB, ANDROID, IOS, SIM, check_stock_sqlite, output

PRIVATE = [*ADB, "shell", "-T", "run-as", ANDROID]
NAME = re.compile(r"craftos-292-[a-zA-Z0-9_-]+")


def require(condition, reason):
    if not condition:
        raise SystemExit(reason)


def wait_for(fn):
    for _ in range(180):
        result = fn()
        if result:
            return result
        time.sleep(0.25)
    raise SystemExit("No QA response before timeout")


def android_dirs():
    for parent in ("code_cache", "cache"):
        files = output(*PRIVATE, "/system/bin/ls", "-1", parent, check=False)
        for name in files.decode().splitlines():
            if NAME.fullmatch(name):
                yield parent + "/" + name


def android_send(path, wrapping):
    # No command arguments or environment variables carry the private bytes.
    require(re.fullmatch(r"(code_cache|cache)/craftos-292-[a-zA-Z0-9_-]+/channel-[123]", path),
            "Invalid private channel")
    script = f"umask 077; mkfifo {path} && [ -p {path} ] && cat > {path}"
    proc = subprocess.run([*PRIVATE, "/system/bin/sh", "-c", shlex.quote(script)],
                          input=wrapping, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                          timeout=30)
    require(proc.returncode == 0, "Android private FIFO failed")


def local_send(path, wrapping):
    os.mkfifo(path, 0o600)

    def writer():
        try:
            return os.open(path, os.O_WRONLY | os.O_NOFOLLOW | os.O_NONBLOCK)
        except OSError as error:
            if error.errno != errno.ENXIO:
                raise
    fd = wait_for(writer)
    try:
        require(stat.S_ISFIFO(os.fstat(fd).st_mode), "Expected a private FIFO")
        require(os.write(fd, wrapping) == len(wrapping), "Incomplete FIFO transfer")
    finally:
        os.close(fd)


def android_pid():
    return output(*ADB, "shell", "pidof", "-s", ANDROID, check=False).strip()


@contextmanager
def launch(platform, target, root):
    if platform == "android":
        require(not android_pid(), "App already running")
        output(*ADB, "shell", "am", "start", "-n", ANDROID + "/.MainActivity")
        try:
            yield None
        finally:
            output(*ADB, "shell", "am", "force-stop", ANDROID)
            wait_for(lambda: not android_pid())
        return

    ios = platform == "ios"
    command = [*SIM, "launch", "--console", target, IOS] if ios else [target]
    with subprocess.Popen(command, env=None if ios else dict(os.environ, TMPDIR=str(root)),
                          stdout=subprocess.PIPE, stderr=subprocess.STDOUT) as app:
        try:
            yield app
        finally:
            if ios:
                output(*SIM, "terminate", target, IOS)
            try:
                logs, _ = app.communicate(timeout=20)
            except subprocess.TimeoutExpired:
                app.kill()
                app.wait()
                raise SystemExit("App stop timed out") from None
            if not ios:
                require(app.returncode == 0, "Linux probe failed")
            check_output(logs)


def check_output(logs):
    require(not re.search(rb"(?i)qa292-private-|pragma\s+key\b|[a-f0-9]{64}|[a-z0-9+/]{43}=", logs),
            "Unexpected content in app output, details suppressed")


def run(platform, target, root):
    android = platform == "android"
    if android:
        require(any(output(*ADB, "shell", "getprop", prop).strip() == b"1"
                    for prop in ("ro.kernel.qemu", "ro.boot.qemu")), "Expected emulator")
        output(*PRIVATE, "/system/bin/pwd")
    else:
        require(root.is_absolute() and root.is_dir(), "Missing private app sandbox")

    def locate():
        if android:
            paths = list(android_dirs())
        else:
            paths = [f for f in root.rglob("craftos-292-*") if NAME.fullmatch(f.name)
                     and f.is_dir() and not f.is_symlink() and f.resolve().is_relative_to(root.resolve())]
        require(len(paths) <= 1, "Ambiguous temporary QA context")
        return paths[0] if paths else None

    require(not locate(), "Expected fresh disposable app")
    wrapping = bytearray(secrets.token_bytes(32))
    processes = set()
    folder = None
    try:
        for phase in (1, 2, 3):
            print("Launch", phase, flush=True)
            with launch(platform, target, root) as app:
                current = wait_for(locate)
                require(folder is None or current == folder, "Temporary app directory changed")
                folder = current

                def read(name):
                    if android:
                        return output(*PRIVATE, "/system/bin/cat", folder + "/" + name, check=False)
                    file = folder / name
                    return file.read_bytes() if file.is_file() and not file.is_symlink() else b""

                pid = wait_for(lambda: read(f"request-{phase}"))
                require(re.fullmatch(rb"[1-9][0-9]*", pid) and pid not in processes,
                        "Expected a distinct app process")
                processes.add(pid)
                channel = f"channel-{phase}"
                if android:
                    require(android_pid() == pid, "Unexpected Android process")
                    android_send(folder + "/" + channel, wrapping)
                else:
                    require(app.poll() is None and (platform == "ios" or app.pid == int(pid)),
                            "App stopped before handoff")
                    local_send(folder / channel, wrapping)
                stage = wait_for(lambda: read(f"done-{phase}"))
                require(stage != b"channel", "Private handoff failed")
                require(stage == b"passed", "Queue stage failed")
                image = read("offline.db")
                require(len(image) >= 4096 and b"qa292-private-" not in image and
                        not image.startswith(b"SQLite format 3"), "Invalid encrypted image")
                if android:
                    size = output(*PRIVATE, "/system/bin/stat", "-c", "%s", folder + "/offline.db")
                    require(str(len(image)).encode() == size.strip() and android_pid() == pid,
                            "Incomplete Android evidence")
                    check_output(output(*ADB, "logcat", "-d", "--pid=" + pid.decode()))
                if platform == "ios":
                    require(app.poll() is None, "Simulator ended before explicit stop")
                check_stock_sqlite(image)
            print("Stopped", phase, flush=True)
    finally:
        wrapping[:] = bytes(len(wrapping))
    print("Three distinct app processes. Four stable operations. Foreign profile rejected.")
    print("Lost time response replayed once without duplicate. Report confirmed.")
    print("Material and money preserved local and conflicting server states.")
    print("Simulated grant: allowed at 72 h minus 1 us, writes and reads refused at 72 h.")


if __name__ == "__main__":
    try:
        match sys.argv[1:]:
            case ["android"]:
                run("android", None, None)
            case ["ios", device]:
                data = output(*SIM, "get_app_container", device, IOS, "data").strip().decode()
                run("ios", device, Path(data))
            case ["linux", exe]:
                with tempfile.TemporaryDirectory() as sandbox:
                    run("linux", exe, Path(sandbox))
            case _:
                raise SystemExit("Expected android, ios <simulator> or linux <test executable>")
    except (OSError, ValueError, subprocess.SubprocessError):
        raise SystemExit("Native QA operation failed, details suppressed") from None
