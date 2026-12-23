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
QA = "craftos-attendance-probe"
SECRET = re.compile(rb"(?i)native-359-synthetic|pragma\s+key\b|[0-9a-f]{64}|[a-z0-9+/]{43}=")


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
    require(len(public) == 91 and 8 <= len(signature) <= 72, "Invalid native proof sizes")
    ids = ["00000000-0000-0000-0000-00000000000" + str(n) for n in range(1, 8)]
    if phase == "2":
        canonical = "CraftOS offline v1\n" + "/".join(ids[:5]) + "\n" + ids[5] + "/" + ids[6] + "/0"
    else:
        canonical = "CraftOS mobile own-attendance delivery v1\n" + ids[5] + "/7\n" + "A" * 64
    with tempfile.TemporaryDirectory() as tmp:
        public_file, proof = Path(tmp)/"public.der", Path(tmp)/"proof.der"
        public_file.write_bytes(public)
        proof.write_bytes(signature)
        status = subprocess.run(["openssl", "dgst", "-sha256", "-keyform", "DER", "-verify",
                                 str(public_file), "-signature", str(proof)],
                                input=canonical.encode(), capture_output=True, timeout=10)
        require(status.returncode == 0, "Scoped signature verification failed")
    return public


def verify_avd():
    require(os.getenv("HOSTED") == "github-hosted" and os.getenv("GITHUB_ACTIONS") == "true"
            and os.getenv("GITHUB_REPOSITORY") == "rygos/CraftOS"
            and os.getenv("GITHUB_REF") == "refs/heads/test/p06-03-native-attendance"
            and os.getenv("ANDROID_SERIAL") == "emulator-5554", "Expected disposable runner")
    require(output(*ADB, "emu", "avd", "name").splitlines()[0] == b"craftos359", "Expected test AVD")
    require(any(output(*ADB, "shell", "getprop", x).strip() == b"1"
                for x in ["ro.kernel.qemu","ro.boot.qemu"]), "Expected emulator")


def unlocked():
    return b"RUNNING_UNLOCKED" in output(*ADB, "shell", "am", "get-started-user-state", "0")



def state(root, phase):
    return output(*APP, "/system/bin/cat", root + "/result-" + phase, check=False)


def still_prompt(root, phase):
    require(not state(root, phase), "Result arrived before expected credential confirmation")
    confirm_ui(root, phase)


def run(number, pin):
    verify_avd()
    phase = str(number)
    print("Starting attendance native probe", phase, flush=True)
    require(not app_pid(), "App already active")
    output(*ADB, "shell", "am", "start", "-n", ANDROID + "/.MainActivity")
    try:
        pid = wait(app_pid)
        require(re.fullmatch(rb"[1-9][0-9]*", pid), "Invalid PID")
        root = wait(fixture)
        command = f"umask 077; echo {phase} > {root}/next && mv {root}/next {root}/phase"
        output(*APP, "/system/bin/sh", "-c", shlex.quote(command))
        if number in (2, 3, 5, 6, 7, 8):
            print("Verified actual system credential dialog", confirm_ui(root, phase), flush=True)
            if number == 5:
                output(*ADB, "shell", "input", "keyevent", "KEYCODE_BACK")
                if any(b"BiometricPrompt" in line or b"ConfirmLockPassword" in line for line in focused()):
                    output(*ADB, "shell", "input", "keyevent", "KEYCODE_BACK")
                print("Canceled actual system credential prompt", flush=True)
            else:
                if number == 6:
                    wait(lambda: output(*APP, "/system/bin/cat", root + "/expired-6", check=False) == b"ready")
                    still_prompt(root, phase)
                    print("Held actual system prompt until test budget elapsed", flush=True)
                if number == 7:
                    revoke = f"umask 077; echo go > {root}/next-revoke && mv {root}/next-revoke {root}/revoke-7"
                    output(*APP, "/system/bin/sh", "-c", shlex.quote(revoke))
                    wait(lambda: output(*APP, "/system/bin/cat", root + "/revoked-7", check=False) == b"ready")
                    still_prompt(root, phase)
                    print("Actual witness invalidated while system prompt held", flush=True)
                # Revalidate trusted system UI immediately before entering only
                # this disposable emulator's ephemeral credential.
                still_prompt(root, phase)
                authorize(pin)
                print("Confirmed disposable credential via actual system UI", flush=True)
        outcome = wait(lambda: state(root, phase))
        require(outcome == b"passed", "Native attendance probe did not pass")
        require(not SECRET.search(output(*ADB, "logcat", "-d", "--pid=" + pid.decode())),
                "Unexpected app output, diagnostics suppressed")
        path = folder()
        image = output(*APP, "/system/bin/cat", path + "/offline.db")
        require(len(image) >= 4096 and b"native-359-synthetic" not in image, "Invalid encrypted file")
        if number == 2:
            check_stock_sqlite(image)
        envelope = output(*APP, "/system/bin/cat", path + "/sealed")
        require(len(envelope) == 60, "Missing existing wrapped key")
        proof = None
        if number in (2, 3, 8):
            proof = verify_proof(root, phase)
        else:
            require(not output(*APP, "/system/bin/cat", root + "/proof-" + phase, check=False),
                    "Denied case exposed signature")
            require(not output(*APP, "/system/bin/cat", root + "/public-" + phase, check=False),
                    "Denied case exposed public proof")
        return hashlib.sha256(image).digest(), hashlib.sha256(envelope).digest(), proof
    finally:
        output(*ADB, "shell", "am", "force-stop", ANDROID)
        wait(lambda: not app_pid())
        print("Stopped actual probe process", phase, flush=True)


def check():
    verify_avd()
    require(not fixture() and unlocked(), "Expected a fresh unlocked disposable emulator installation")
    pin = credential()
    require(b"pin set" in private("locksettings set-pin " + pin).lower(),
            "Synthetic credential initialization failed")
    # Keep awake only on the owned ephemeral emulator, never a user's device.
    output(*ADB, "shell", "svc", "power", "stayon", "true")
    saved, envelope, enrolled = run(2, pin)
    require(enrolled is not None, "Missing enrollment proof")
    for phase in (3, 4, 5, 6, 7, 8):
        current, wrapped, proof = run(phase, pin)
        require(current == saved and wrapped == envelope, "Native signature changed encrypted original")
        if phase in (3, 8):
            require(proof == enrolled, "Native signature key changed")
    print("Android existing-key P-256 proof, exact domain, actual credential cancel/expiry/revoke,")
    print("wrong scope/witness/boot/codec and unchanged encrypted original verified.")


if __name__ == "__main__":
    try:
        check()
    except (OSError, ValueError, IndexError, subprocess.SubprocessError):
        raise SystemExit("Native attendance QA command failed. Private diagnostics withheld.") from None
