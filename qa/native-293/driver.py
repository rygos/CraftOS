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


def diagnostic(root):
    # Synthetic diagnosis only on a private throwaway build copy. No access
    # branches, inputs or outputs change. Every log line is a fixed code.
    kt = root / "android/app/src/main/kotlin/de/craftos/craftos_mobile"
    for file, markers in [
        ("OfflineDevice.kt", [
            ('        if (outcome != Activity.RESULT_OK || !available()) {', 'confirmation-cancelled', True),
            ('        busy = true', 'confirmed', False),
            ('            activity.runOnUiThread {', 'vault-return', False),
            ('                    else result.success(material)', 'finish', True)
        ]),
        ("OfflineVault.kt", [
            ('        check(!keys.containsAlias(name)', 'before-create', False),
            ('        val aes = KeyGenerator', 'before-keygen', False),
            ('        cipher.init(Cipher.ENCRYPT_MODE', 'before-wrap', False),
            ('        cipher.updateAAD(request.binding)', 'before-aad', False),
            ('        val ciphertext = try {', 'before-seal', False),
            ('        check(cipher.iv.size', 'before-seal-size', False),
            ('        val signer = KeyPairGenerator', 'before-proof-key', False),
            ('        signer.generateKeyPair()', 'before-pair', False),
            ('        check(wrapped.createNewFile())', 'before-write', False),
            ('        check(keys.containsAlias(signing)', 'before-profile-check', False),
            ('        val result = mutableMapOf', 'signature-start', False),
            ('            signer.initSign', 'before-sign', False),
            ('            result["signature"] = signer.sign()', 'before-der', False),
            ('        val envelope = wrapped.readBytes()', 'before-read', False),
            ('        cipher.init(Cipher.DECRYPT_MODE', 'before-unwrap', False),
            ('        result["key"] = cipher.doFinal', 'before-open', False),
            ('        return result', 'returned', False)
        ])
    ]:
        path = kt/file
        old = path.read_text()
        temp = []
        for line in old.splitlines(keepends=True):
            def mark(after):
                for prefix, label, following in markers:
                    if line.startswith(prefix) and following == after:
                        temp.append('            android.util.Log.i("QaStep", "'+label+'")\n')
            mark(False)
            temp.append(line)
            mark(True)
        body = ''.join(temp)
        assert all(('"'+label+'"') in body for _,label,_ in markers)
        assert ''.join(x for x in temp if 'android.util.Log.i("QaStep"' not in x) == old
        path.write_text(body)


def evidence(root, phase, pid):
    rows = output(*ADB, "logcat", "-d", "-v", "raw", "--pid=" + pid.decode(), "QaStep:I", "*:S")
    allowed = {b"confirmation-cancelled", b"confirmed", b"vault-return", b"finish",
               b"before-create", b"before-keygen", b"before-wrap", b"before-aad", b"before-seal",
               b"before-seal-size", b"before-proof-key", b"before-pair", b"before-write",
               b"before-profile-check", b"signature-start", b"before-sign", b"before-der", b"before-read",
               b"before-unwrap", b"before-open", b"returned"}
    print("Completed stages", [s.decode() for s in rows.splitlines() if s.strip() in allowed], flush=True)
    entries = output(*APP, "/system/bin/ls", "-1", root, check=False).decode().splitlines()
    print("Probe received proof", ("proof-"+phase) in entries, "clock", "first-sample" in entries, flush=True)
    if any(re.fullmatch(rb"craftos\.offline\.[0-9a-f]{64}", x) for x in
           output(*APP,"/system/bin/ls","-1","no_backup",check=False).splitlines()):
        path = folder()
        names = output(*APP,"/system/bin/ls","-1",path,check=False).splitlines()
        print("Private file status: wrapped", b"sealed" in names, "database", b"offline.db" in names, flush=True)
        original = output(*APP, "/system/bin/pwd").strip()
        resolved = output(*APP, "/system/bin/realpath", path, check=False).strip()
        print("App-relative parent is already canonical", resolved == original+b"/"+path.encode(), flush=True)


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
            if phase == "8":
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
        state = wait(result)
        evidence(root, phase, pid)
        require(state == b"passed", "Native device probe refused an expected state")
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
            and os.getenv("GITHUB_REF") == "refs/heads/test/p06-04-native-geraet"
            and os.getenv("ANDROID_SERIAL") == "emulator-5554", "Expected disposable runner")
    require(output(*ADB, "emu", "avd", "name").splitlines()[0] == b"craftos293", "Expected test AVD")
    require(any(output(*ADB, "shell", "getprop", x).strip() == b"1"
                for x in ["ro.kernel.qemu","ro.boot.qemu"]), "Expected emulator")


def unlocked():
    return b"RUNNING_UNLOCKED" in output(*ADB, "shell", "am", "get-started-user-state", "0")


def wake(pin):
    output(*ADB, "shell", "input", "keyevent", "KEYCODE_WAKEUP")
    def shown():
        return b"mWakefulness=Awake" in output(*ADB, "shell", "dumpsys", "power")
    wait(shown)
    output(*ADB, "shell", "input", "swipe", "480", "1650", "480", "250", "400")
    def has_pin_prompt():
        ui = output(*ADB, "exec-out", "uiautomator", "dump", "/dev/tty",check=False)
        return any(entry in ui for entry in (b"com.android.systemui:id/pinEntry",
            b"com.android.systemui:id/keyguard_pin_view", b"com.android.systemui:id/key0"))
    def keyguard_or_desktop():
        if has_pin_prompt():
            return "confirm"
        if unlocked() and b"mCurrentFocus" in output(*ADB, "shell", "dumpsys", "window", "displays"):
            lines = output(*ADB, "shell", "dumpsys", "window", "displays").splitlines()
            if any(b"mCurrentFocus" in x and b"launcher" in x.lower() for x in lines):
                return "desktop"
    if wait(keyguard_or_desktop) == "confirm":
        authorize(pin)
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
        return output(*ADB, "shell", "getprop", "sys.boot_completed", check=False).strip() == b"1" \
            and output(*ADB, "shell", "settings", "get", "global", "boot_count", check=False).strip() != count
    wait(booted, seconds=220)
    verify_avd()
    changed = output(*ADB, "shell", "settings", "get", "global", "boot_count").strip()
    require(changed.isdigit() and int(changed) > int(count) and not unlocked(), "Expected a real locked Android boot")
    wake(pin)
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
        if sys.argv[1:] == ["instrument"]:
            diagnostic(Path.cwd())
        else:
            check()
    except (OSError, ValueError, IndexError, subprocess.SubprocessError):
        raise SystemExit("Native QA command failed. Private diagnostics withheld.") from None
