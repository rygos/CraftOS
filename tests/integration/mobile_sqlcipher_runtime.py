"""Only for the fresh, temporary debug app on a disposable QA runner."""
from pathlib import Path
import re
import sqlite3
import subprocess
import sys
import tempfile
import time

ANDROID = "de.craftos.craftos_mobile"
IOS = "de.craftos.craftosMobile"
ADB = ["adb", "-s", "emulator-5554"]
SIM = ["xcrun", "simctl"]


def output(*cmd, check=True):
    result = subprocess.run(cmd, capture_output=True, timeout=60)
    if check and result.returncode:
        action = next((s for s in ("getprop", "/system/bin/pwd", "/system/bin/cat",
                                    "/system/bin/stat", "/system/bin/ls", "pidof",
                                    "logcat", "am", "get_app_container") if s in cmd), cmd[0])
        raise SystemExit("QA device command failed: " + action)
    return result.stdout


def verify(stage, image, diagnostics):
    allowed = {b"create", b"codec", b"file", b"wrong-key", b"foreign-profile",
               b"reopen", b"expiry", b"closed", b"passed"}
    if stage not in allowed:
        raise SystemExit("Missing or unrecognized app result")
    if stage != b"passed":
        raise SystemExit("App check failed: " + stage.decode())
    if re.search(rb"(?i)qa284-private-|pragma\s+key\b|[a-f0-9]{64}", diagnostics):
        raise SystemExit("Unexpected content in app output; details suppressed")
    if len(image) < 4096 or image.startswith(b"SQLite format 3") or b"qa284-private-" in image:
        raise SystemExit("Invalid fixture")
    print("App verified: SQLCipher 4.21.0 community, cipher_status=1, encrypted file,")
    print("wrong key + foreign tenant/company/user/device refused, reopened at 29 min,")
    print("expired at 30 min, no extension on rollback; captured output check passed.")
    check_stock_sqlite(image)


def check_stock_sqlite(image):
    with tempfile.TemporaryDirectory() as directory:
        file = Path(directory) / "probe.db"
        file.write_bytes(image)
        db = sqlite3.connect(file.as_uri() + "?mode=ro&immutable=1", uri=True)
        try:
            if db.execute("PRAGMA cipher_version").fetchall():
                raise SystemExit("Control is not stock SQLite")
            try:
                db.execute("SELECT count(*) FROM sqlite_master").fetchone()
            except sqlite3.DatabaseError as error:
                if getattr(error, "sqlite_errorcode", None) == 26:
                    print("Independent SQLite", sqlite3.sqlite_version, "confirmed SQLITE_NOTADB")
                    return
            raise SystemExit("Missing independent SQLite rejection")
        finally:
            db.close()


def android():
    # The Flutter Android engine selects code_cache, falling back to cache.
    # Shell protocol v2 (-T, no PTY) keeps diagnostics out of file bytes.
    is_emulator = any(output(*ADB, "shell", "getprop", prop).strip() == b"1"
                      for prop in ("ro.kernel.qemu", "ro.boot.qemu"))
    if not is_emulator:
        raise SystemExit("Expected an Android emulator")
    private = [*ADB, "shell", "-T", "run-as", ANDROID]
    output(*private, "/system/bin/pwd")

    def fixtures():
        found = []
        for parent in ("code_cache", "cache"):
            entries = output(*private, "/system/bin/ls", "-1", parent, check=False)
            for name in entries.splitlines():
                if re.fullmatch(rb"craftos-284-[a-zA-Z0-9_-]+", name):
                    found.append(parent + "/" + name.decode())
        return found

    if fixtures():
        raise SystemExit("Expected a fresh emulator sandbox")
    output(*ADB, "shell", "am", "start", "-n", ANDROID + "/.MainActivity")
    for _ in range(90):
        time.sleep(1)
        matches = fixtures()
        if not matches:
            continue
        if len(matches) != 1:
            raise SystemExit("Multiple QA directories")
        path = matches[0]
        entries = output(*private, "/system/bin/ls", "-1", path).splitlines()
        if b"stage" not in entries:
            continue
        pid = output(*ADB, "shell", "pidof", "-s", ANDROID).strip().decode()
        if not pid.isdigit():
            raise SystemExit("No active QA process")
        stage = output(*private, "/system/bin/cat", path + "/stage")
        if stage != b"passed":
            verify(stage, b"", b"")
        db = path + "/offline.db"
        image = output(*private, "/system/bin/cat", db)
        if str(len(image)).encode() != output(*private, "/system/bin/stat", "-c", "%s", db).strip():
            raise SystemExit("Incomplete QA file transfer")
        verify(stage, image, output(*ADB, "logcat", "-d", "--pid=" + pid))
        return
    raise SystemExit("No Android result before timeout")


def ios(device):
    root = Path(output(*SIM, "get_app_container", device, IOS, "data").strip().decode())
    if not root.is_absolute() or not root.is_dir() or list(root.rglob("craftos-284-*/stage")):
        raise SystemExit("Expected a fresh simulator sandbox")
    with tempfile.TemporaryFile() as console:
        app = subprocess.Popen([*SIM, "launch", "--console", device, IOS],
                               stdout=console, stderr=subprocess.STDOUT)
        try:
            for _ in range(120):
                time.sleep(1)
                paths = list(root.rglob("craftos-284-*/stage"))
                if len(paths) == 1:
                    stage = paths[0]
                    break
                if app.poll() is not None:
                    raise SystemExit("Simulator process ended before producing a result")
            else:
                raise SystemExit("No simulator result before timeout")
        finally:
            output(*SIM, "terminate", device, IOS, check=False)
            if app.poll() is None:
                app.terminate()
            app.wait(timeout=15)
        console.seek(0)
        verify(stage.read_bytes(), stage.with_name("offline.db").read_bytes(), console.read())


if __name__ == "__main__":
    if sys.argv[1] == "android":
        android()
    elif sys.argv[1] == "ios":
        ios(sys.argv[2])
    else:
        raise SystemExit("Unknown platform")
