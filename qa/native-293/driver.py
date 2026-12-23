"""Only for the fresh leased GitHub-hosted AVD created by this workflow."""
from pathlib import Path
import hashlib
import os
import re
import secrets
import shlex
import subprocess
import sys
import time
import tempfile

sys.path.insert(0, str(Path(os.environ["GITHUB_WORKSPACE"])/"controls/tests/integration"))
from mobile_sqlcipher_runtime import ADB, ANDROID, check_stock_sqlite, output

APP = [*ADB, "shell", "-T", "run-as", ANDROID]
QA = "craftos-device-probe"
SECRET = re.compile(rb"(?i)private-293-synthetic|pragma\s+key\b|[0-9a-f]{64}|[a-z0-9+/]{43}=")


def require(ok, text):
    if not ok:
        raise SystemExit(text)


def wait(fn, seconds=75):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        value = fn()
        if value:
            return value
        time.sleep(.5)
    raise SystemExit("Timed out during " + fn.__name__)


def private(command):
    # Only on this disposable test emulator. No credentials in the host argv or logs.
    r = subprocess.run([*ADB, "shell", "-T", "/system/bin/sh"], input=(command + "\n").encode(),
                       capture_output=True, timeout=30)
    require(r.returncode == 0 and b"Exception" not in r.stderr, "Emulator credential operation failed")
    return r.stdout


def credential():
    return ''.join(str(secrets.randbelow(10)) for _ in range(8))


def authorize(pin):
    # Type the one known, freshly enrolled credential once through the normal UI.
    keys = " ".join("KEYCODE_" + char for char in pin)
    private("input keyevent " + keys + " KEYCODE_ENTER")


def focused():
    windows = output(*ADB, "shell", "dumpsys", "window", "displays")
    return [line for line in windows.splitlines() if b"mCurrentFocus" in line]


def prompt_type(focus, ui):
    # API 34 Settings may delegate to the system credential-only BiometricPrompt.
    # The caller requests our synthetic credential only for these two trusted UIs.
    if any(b"BiometricPrompt" in line for line in focus):
        if b"com.android.systemui:id/lockPassword" in ui and b"CraftOS" in ui:
            return "SystemUI"
    if any(b"ConfirmLockPassword" in line and b"com.android.settings" in line for line in focus):
        if b"com.android.settings:id/password_entry" in ui or b"com.android.settings:id/lockPassword" in ui:
            return "Settings"
    return None


def confirm_ui(root, phase):
    evidence = set()

    def credential_window():
        if output(*APP, "/system/bin/cat", root + "/result-" + phase, check=False):
            raise SystemExit("Refusal before displaying confirmation")
        focus = focused()
        ui = output(*ADB, "exec-out", "uiautomator", "dump", "/dev/tty", check=False)
        for name, seen in {
            "BiometricPrompt": any(b"BiometricPrompt" in x for x in focus),
            "Settings": any(b"com.android.settings" in x for x in focus),
            "app": any(ANDROID.encode() in x for x in focus),
            "SystemUI": b"com.android.systemui" in ui,
            "dialog title": b"CraftOS" in ui,
            "credential input": b"lockPassword" in ui or b"password_entry" in ui,
            "lock screen": b"pinEntry" in ui or b"keyguard_pin_view" in ui,
            "no focus": not focus,
        }.items():
            if seen and name not in evidence:
                print("Observed system UI category:", name, flush=True)
                evidence.add(name)
        return prompt_type(focus, ui)
    return wait(credential_window)


def fixture():
    paths = []
    for root in ("cache", "code_cache"):
        entries = output(*APP, "/system/bin/ls", "-1", root, check=False).decode().splitlines()
        if QA in entries:
            paths.append(root + "/" + QA)
    require(len(paths) <= 1, "Ambiguous private fixture")
    return paths[0] if paths else None


def app_pid():
    return output(*ADB, "shell", "pidof", "-s", ANDROID, check=False).strip()


def folder():
    paths = output(*APP, "/system/bin/ls", "-1", "no_backup", check=False).decode().splitlines()
    verified = [n for n in paths if re.fullmatch(r"craftos\.offline\.[0-9a-f]{64}", n)]
    require(len(verified) == 1, "Expected a single private profile")
    return "no_backup/" + verified[0]


def verify_proof(root, phase):
    public = output(*APP, "/system/bin/cat", root + "/public-" + phase)
    signature = output(*APP, "/system/bin/cat", root + "/proof-" + phase)
    ids = ["00000000-0000-0000-0000-00000000000" + str(n) for n in range(1, 8)]
    canonical = "CraftOS offline v1\n" + "/".join(ids[:5]) + "\n" + ids[5] + "/" + (ids[6] + "/0" if phase == "2" else ids[6][:-1] + "9/1")
    with tempfile.TemporaryDirectory() as tmp:
        public_file, proof = Path(tmp)/"public.der", Path(tmp)/"proof.der"
        public_file.write_bytes(public)
        proof.write_bytes(signature)
        status = subprocess.run(["openssl", "dgst", "-sha256", "-keyform", "DER", "-verify",
                                 str(public_file), "-signature", str(proof)],
                                input=canonical.encode(), capture_output=True, timeout=10)
        require(status.returncode == 0, "Scoped signature verification failed")
    return public


def run(number, pin=None):
    phase = str(number)
    print("Starting probe", phase, flush=True)
    require(not app_pid(), "App already active")
    output(*ADB, "shell", "am", "start", "-n", ANDROID + "/.MainActivity")
    try:
        pid = wait(app_pid)
        require(re.fullmatch(rb"[1-9][0-9]*", pid), "Invalid PID")
        root = wait(fixture)
        command = f"umask 077; echo {phase} > {root}/next && mv {root}/next {root}/phase"
        output(*APP, "/system/bin/sh", "-c", shlex.quote(command))
        if pin:
            print("Verified system credential dialog", confirm_ui(root, phase), flush=True)
            if phase in ("8", "11"):
                output(*ADB, "shell", "input", "keyevent", "KEYCODE_BACK")
                # The first Back may only have dismissed the keyboard.
                if any(b"BiometricPrompt" in x or b"ConfirmLockPassword" in x for x in focused()):
                    output(*ADB, "shell", "input", "keyevent", "KEYCODE_BACK")
                print("Canceled the system prompt", flush=True)
            else:
                authorize(pin)
                print("Confirmed local test credential through system prompt", flush=True)

        def result():
            return output(*APP, "/system/bin/cat", root + "/result-" + phase, check=False)
        outcome = wait(result)
        if number == 2:
            # Verify the platform alias on this single-user throwaway AVD.
            # Never print the app path, profile identifier or file contents.
            alias = "/data/user/0/" + ANDROID + "/no_backup"
            resolved = output(*APP, "/system/bin/realpath", alias, check=False).strip()
            private = output(*APP, "/system/bin/realpath", "no_backup", check=False).strip()
            require(resolved and private == resolved, "Ambiguous private app root")
            print("Android app data alias canonicalized", resolved != alias.encode(), flush=True)
        if outcome != b"passed":
            states = output(*APP, "/system/bin/ls", "-1", root, check=False).decode().splitlines()
            print("Public proof produced", "proof-" + phase in states, "Clock sampled",
                  "first-sample" in states, flush=True)
            raise SystemExit("Native device probe refused an expected state")
        require(not SECRET.search(output(*ADB, "logcat", "-d", "--pid=" + pid.decode())),
                "Unexpected app output, diagnostics suppressed")
        if number == 1:
            return None
        path = folder()
        image = output(*APP, "/system/bin/cat", path + "/offline.db")
        require(len(image) >= 4096 and b"private-293-synthetic" not in image, "Invalid file")
        check_stock_sqlite(image)
        envelope = output(*APP, "/system/bin/cat", path + "/sealed")
        require(len(envelope) == 60, "Missing private wrapped key")
        proof = verify_proof(root, phase) if number in (2, 3) else None
        return hashlib.sha256(image).digest(), envelope, proof
    finally:
        output(*ADB, "shell", "am", "force-stop", ANDROID)
        wait(lambda: not app_pid())
        print("Stopped probe", phase, flush=True)


def verify_avd():
    require(os.getenv("HOSTED") == "github-hosted" and os.getenv("GITHUB_ACTIONS") == "true"
            and os.getenv("GITHUB_REPOSITORY") == "rygos/CraftOS"
            and os.getenv("GITHUB_REF") == "refs/heads/test/p06-01-native-witness"
            and os.getenv("ANDROID_SERIAL") == "emulator-5554", "Expected disposable runner")
    require(output(*ADB, "emu", "avd", "name").splitlines()[0] == b"craftos293", "Expected test AVD")
    require(any(output(*ADB, "shell", "getprop", x).strip() == b"1"
                for x in ["ro.kernel.qemu","ro.boot.qemu"]), "Expected emulator")


def unlocked():
    return b"RUNNING_UNLOCKED" in output(*ADB, "shell", "am", "get-started-user-state", "0")


def keyguard_state(focus, ui, user_unlocked):
    # Only use the PIN previously set on this isolated AVD at a recognizable
    # system keyguard. Never type it at an unknown window.
    window = any(any(s in line for s in (b"NotificationShade", b"Keyguard", b"StatusBar", b"com.android.systemui"))
                 for line in focus)
    system = b'package="com.android.systemui"' in ui
    entry = any(value in ui for value in (b"com.android.systemui:id/pinEntry",
                b"com.android.systemui:id/keyguard_pin_view", b"com.android.systemui:id/key0"))
    if system and window and entry:
        return "confirm"
    if user_unlocked and any(b"launcher" in line.lower() for line in focus):
        return "desktop"
    if system and window:
        return "keyguard"
    return "wait"


def wake(pin, *, after_boot=False):
    output(*ADB, "shell", "input", "keyevent", "KEYCODE_WAKEUP")
    def shown():
        return b"mWakefulness=Awake" in output(*ADB, "shell", "dumpsys", "power")
    wait(shown)

    seen = set()
    gestures = 0
    def keyguard_or_desktop():
        nonlocal gestures
        if not shown():
            output(*ADB, "shell", "input", "keyevent", "KEYCODE_WAKEUP")
            return None
        ui = output(*ADB, "exec-out", "uiautomator", "dump", "/dev/tty", check=False)
        focus = focused()
        active = unlocked()
        state = keyguard_state(focus, ui, active)
        for category, present in {
            "user still locked": not active,
            "user unlocked": active,
            "UI not ready": b'<hierarchy' not in ui,
            "SystemUI visible": b'package="com.android.systemui"' in ui,
            "notification shade": any(b'NotificationShade' in f for f in focus),
            "SystemUI focus": any(b'com.android.systemui' in f for f in focus),
            "keyguard visible": b'keyguard' in ui.lower(),
            "input visible": b'pinEntry' in ui or b'keyguard_pin_view' in ui or b':id/key0' in ui,
            "credential screen": any(b'ConfirmLock' in f for f in focus),
            "PIN confirmed as target": state == "confirm",
            "launcher focused": state == "desktop",
            "system prompt": any(b'Application Error' in f or b'AlertDialog' in f for f in focus),
        }.items():
            if present and category not in seen:
                seen.add(category)
                print("Keyguard observation:", category, flush=True)
        if state == "confirm" or (not after_boot and state == "desktop"):
            return state
        if state == "keyguard" and gestures < 2:
            # A cold boot can report Awake before the lock surface is drawn.
            # Swipe only after SystemUI is present, never blindly at boot.
            output(*ADB, "shell", "input", "swipe", "480", "1650", "480", "250", "400")
            gestures += 1
            print("Keyguard swipe on visible system surface", gestures, flush=True)
    if wait(keyguard_or_desktop) == "confirm":
        authorize(pin)
        print("Confirmed own virtual device at PIN screen", flush=True)
    wait(unlocked)
    def desktop():
        return any(b"launcher" in line.lower() for line in focused())
    wait(desktop)


def check():
    verify_avd()
    require(not fixture() and unlocked(), "Expected a fresh unlocked emulator installation")
    run(1)
    print("Unsecured enrollment refused")
    pin = credential()
    require(b"pin set" in private("locksettings set-pin " + pin).lower(), "Initial synthetic enrollment failed")
    _, sealed, issued = run(2, pin)
    print("Native SQLCipher, scoped P-256 proof and no-backup placement confirmed")
    output(*ADB, "shell", "input", "keyevent", "KEYCODE_SLEEP")
    def display_asleep():
        power = output(*ADB, "shell", "dumpsys", "power")
        return b"mWakefulness=Asleep" in power or b"mWakefulness=Dozing" in power
    wait(display_asleep)
    time.sleep(3)
    wake(pin)
    saved, kept, proof = run(3, pin)
    require(sealed == kept and proof == issued, "Expected identical key binding")
    print("App process restarted. Same device key proved a new request. Pending report retained.")
    for phase in [9, 10, 11]:
        current, stored, _ = run(phase, pin if phase == 11 else None)
        require(saved == current and stored == sealed, "Witness operations must preserve encrypted profile")
    saved, stored, _ = run(12, pin)
    require(stored == sealed, "Restored data key must be the same device key")
    print("Native witness persisted across app processes, cancellation then invalidation survived process restart; foreign witness and pending synthetic legacy row preserved.")
    for phase in [4, 5, 8]:
        current, stored, _ = run(phase, pin)
        require(saved == current and stored == sealed, "Refusal must preserve original files")
    print("Another membership and duplicate creation refused. Encrypted file unchanged.")

    verify_avd()
    count = output(*ADB, "shell", "settings", "get", "global", "boot_count").strip()
    require(count.isdigit(), "No boot evidence")
    print("Restarting only the disposable virtual Android instance", flush=True)
    output(*ADB, "reboot")
    def booted():
        if output(*ADB, "shell", "getprop", "sys.boot_completed", check=False).strip() != b"1":
            return False
        after = output(*ADB, "shell", "settings", "get", "global", "boot_count", check=False).strip()
        return after.isdigit() and int(after) > int(count)
    wait(booted, seconds=220)
    verify_avd()
    changed = output(*ADB, "shell", "settings", "get", "global", "boot_count").strip()
    require(changed.isdigit() and int(changed) > int(count) and not unlocked(), "Expected a real locked Android boot")
    wake(pin, after_boot=True)
    wait(unlocked)
    rebooted, still, _ = run(6, pin)
    require(sealed == still, "Reboot replaced sealed key")
    print("OS reboot confirmed. Reauthorization required. Encrypted profile retained.")

    # Normal removal of our own temporary screen lock invalidates its bound keys.
    verify_avd()
    require(b"cleared" in private("locksettings clear --old " + pin).lower(), "Credential removal failed")
    replacement = credential()
    require(b"pin set" in private("locksettings set-pin " + replacement).lower(), "New test credential unavailable")
    after, original, _ = run(7, replacement)
    require(rebooted == after and original == sealed, "Key loss must preserve encrypted files")
    print("Original key unavailable. No re-creation, deletion or plaintext fallback.")


if __name__ == "__main__":
    try:
        check()
    except (OSError, ValueError, IndexError, subprocess.SubprocessError):
        raise SystemExit("Native QA command failed. Private diagnostics withheld.") from None
