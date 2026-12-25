#!/usr/bin/env python3
"""Stage a separate mobile HTTPS QA app. Container-side only; no build/network.

The caller supplies an independently retained pin for the one already verified
run CA. This helper never reads server.pem or server-key.pem, and never modifies
the normal application, SDK, truststore or any running resource.
"""
from contextlib import contextmanager
from pathlib import Path, PurePosixPath
import argparse
import base64
import hashlib
import hmac
import json
import os
import re
import stat

ROOT = Path(__file__).resolve().parents[3]
QA = "tests/qa/mobile_lab_https/"
MAX_CA = 8192
MAX_SOURCE = 65536
LOCKED_FILES = {
    "apps/mobile/.metadata": "34a3dc8e0f0c13cfcb2eae4a8785c2d4423b8ea1",
    "apps/mobile/analysis_options.yaml": "1fb6852c460e92a728610f331fc7597cfb46c67c",
    "apps/mobile/pubspec.yaml": "84952495fa901fea3b5916bb61f9c3ae2bbafe6e",
    "apps/mobile/pubspec.lock": "18b52e5e4d521779d5857c00252d6ec5bc90f95e",
    "apps/mobile/android/build.gradle.kts": "dbee657bb5b9158516486b3a1b47ef8b6fc72a2a",
    "apps/mobile/android/settings.gradle.kts": "989ac5e463b472d59780570a3616e969e3a728f0",
    "apps/mobile/android/gradle.properties": "e96108cfe4c4d200adab58b532e95774c88e485b",
    "apps/mobile/android/gradle/wrapper/gradle-wrapper.properties": "d094e3c4a0e99950c0fd1b2ec484c9600ef78e87",
    "apps/mobile/android/app/build.gradle.kts": "723cf671f9c7a392b4ac40632c87d3ed34ac70ab",
    "apps/mobile/android/app/src/main/res/xml/data_extraction_rules.xml": "a6d34816476c98ec9d22d311844ee2ddb457707c",
    QA + "lib/lab_channel.dart": "df0875e4be8d0664b2e1f69dc739e22d807881b1",
    QA + "lib/main.dart": "19c6c883544019793d00edf3365c99c01f402cc1",
    QA + "test/lab_channel_test.dart": "76a34c91d474892cc7a467f114d83d26da5a8e93",
}
ORIGINAL_PACKAGE = "de.craftos.craftos_mobile"
QA_PACKAGE_PREFIX = "de.craftos.mobile_lab_https.r"
DIRECTORY_FLAGS = os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW


class StageError(ValueError):
    """Fixed diagnostic only."""


def require(condition):
    if not condition:
        raise StageError("Invalid isolated mobile QA stage")


def run_id(run):
    require(isinstance(run, str) and re.fullmatch(r"[a-f0-9]{32}", run) is not None)
    return run


def application_id(run):
    return QA_PACKAGE_PREFIX + run_id(run)


def _absolute(path):
    path = os.fspath(path)
    parts = PurePosixPath(path).parts
    require(len(parts) >= 2 and parts[0] == "/" and
            "/" + "/".join(parts[1:]) == path and ".." not in parts)
    return parts[1:]


def _private_directory(fd):
    observed = os.fstat(fd)
    require(observed.st_uid == os.geteuid() and stat.S_IMODE(observed.st_mode) == 0o700)


@contextmanager
def _directory(path, *, private):
    parts = _absolute(path)
    fd = os.open("/", DIRECTORY_FLAGS)
    try:
        for part in parts:
            child = os.open(part, DIRECTORY_FLAGS, dir_fd=fd)
            os.close(fd)
            fd = child
        if private:
            _private_directory(fd)
        yield fd
    finally:
        os.close(fd)


@contextmanager
def _relative_parent(fd, relative, *, create=False):
    parts = PurePosixPath(relative).parts
    require(parts and all(part not in ("", ".", "..", "/") for part in parts)
            and "/".join(parts) == relative)
    current = os.dup(fd)
    try:
        for part in parts[:-1]:
            if create:
                try:
                    os.mkdir(part, 0o700, dir_fd=current)
                except FileExistsError:
                    pass
            child = os.open(part, DIRECTORY_FLAGS, dir_fd=current)
            os.close(current)
            current = child
            if create:
                _private_directory(current)
        yield current, parts[-1]
    finally:
        os.close(current)


def _read(fd, filename, maximum, *, private):
    file = os.open(filename, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=fd)
    with os.fdopen(file, "rb") as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1
                and 0 < info.st_size <= maximum)
        if private:
            require(info.st_uid == os.geteuid() and stat.S_IMODE(info.st_mode) == 0o600)
        data = stream.read(maximum + 1)
        require(len(data) == info.st_size)
        return data


def _git_blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()


def _pinned_sources():
    values = {}
    with _directory(ROOT, private=False) as root:
        for relative, expected in LOCKED_FILES.items():
            with _relative_parent(root, relative) as (parent, name):
                value = _read(parent, name, MAX_SOURCE, private=False)
            require(hmac.compare_digest(_git_blob(value), expected))
            values[relative] = value
    return values


def _public_ca(ca_parent, run, pin):
    require(isinstance(pin, str) and re.fullmatch(r"[a-f0-9]{64}", pin) is not None)
    with _directory(ca_parent, private=True) as parent:
        child = os.open(run, DIRECTORY_FLAGS, dir_fd=parent)
        try:
            _private_directory(child)
            data = _read(child, "ca.pem", MAX_CA, private=True)
        finally:
            os.close(child)
    require(hmac.compare_digest(hashlib.sha256(data).hexdigest(), pin))
    lines = data.decode("ascii").split("\n")
    require(len(lines) >= 4 and lines[0] == "-----BEGIN CERTIFICATE-----"
            and lines[-2] == "-----END CERTIFICATE-----" and lines[-1] == ""
            and all(0 < len(line) <= 64 and re.fullmatch(r"[A-Za-z0-9+/=]+", line)
                    for line in lines[1:-2]))
    encoded = "".join(lines[1:-2])
    require(base64.b64encode(base64.b64decode(encoded, validate=True)).decode("ascii") == encoded)
    return data


def _write(parent, relative, data):
    with _relative_parent(parent, relative, create=True) as (directory, filename):
        file = os.open(filename, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                       0o600, dir_fd=directory)
        with os.fdopen(file, "wb") as stream:
            stream.write(data)
            os.fchmod(stream.fileno(), 0o600)


MANIFEST = """<manifest xmlns:android="http://schemas.android.com/apk/res/android"
    xmlns:tools="http://schemas.android.com/tools">
    <uses-permission android:name="android.permission.INTERNET"/>
    <application android:label="CraftOS HTTPS-Testkanal (QA)"
        android:allowBackup="false" android:fullBackupContent="false"
        android:dataExtractionRules="@xml/data_extraction_rules"
        android:usesCleartextTraffic="false" android:name="${applicationName}">
        <!-- The inherited AndroidX profiling receiver is not needed by this
             one-use synthetic status probe; keep the merged QA target minimal. -->
        <receiver android:name="androidx.profileinstaller.ProfileInstallReceiver"
            tools:node="remove"/>
        <activity android:name=".MainActivity" android:exported="true"
            android:launchMode="singleTop" android:taskAffinity=""
            android:theme="@style/LaunchTheme"
            android:configChanges="orientation|keyboardHidden|keyboard|screenSize|smallestScreenSize|locale|layoutDirection|fontScale|screenLayout|density|uiMode"
            android:hardwareAccelerated="true" android:windowSoftInputMode="adjustResize">
            <meta-data android:name="io.flutter.embedding.android.NormalTheme"
                android:resource="@style/NormalTheme"/>
            <intent-filter>
                <action android:name="android.intent.action.MAIN"/>
                <category android:name="android.intent.category.LAUNCHER"/>
            </intent-filter>
        </activity>
        <meta-data android:name="flutterEmbedding" android:value="2"/>
    </application>
</manifest>
"""
STYLES = """<resources>
    <style name="LaunchTheme" parent="@android:style/Theme.Material.NoActionBar">
        <item name="android:windowBackground">@android:color/white</item>
    </style>
    <style name="NormalTheme" parent="@android:style/Theme.Material.NoActionBar">
        <item name="android:windowBackground">@android:color/white</item>
    </style>
</resources>
"""


def stage(private_parent, ca_parent, run, expected_ca_pin):
    """Create only a new, empty, run-private app and public CA defines file.

    Failure leaves the caller's own incomplete stage for scoped cleanup, never
    a reusable app. The original verified certificate profile must have been
    checked separately by tls_identity.verify_fixture in the server context.
    """
    require(os.geteuid() != 0)
    run_id(run)
    package = application_id(run)
    destination = Path(private_parent)
    ca_root = Path(ca_parent)
    _absolute(private_parent)
    _absolute(ca_parent)
    require(not destination.is_relative_to(ROOT) and not ROOT.is_relative_to(destination)
            and not ca_root.is_relative_to(ROOT) and not ROOT.is_relative_to(ca_root)
            and not destination.is_relative_to(ca_root) and not ca_root.is_relative_to(destination))
    values = _pinned_sources()
    ca = _public_ca(ca_parent, run, expected_ca_pin)
    defines = {
        "CRAFTOS_QA_RUN": run,
        "CRAFTOS_QA_CA_PEM_B64": base64.b64encode(ca).decode("ascii"),
        "CRAFTOS_QA_CA_SHA256": expected_ca_pin,
    }
    app_gradle = "apps/mobile/android/app/build.gradle.kts"
    gradle = values[app_gradle].decode("utf-8")
    for field in ("namespace", "applicationId"):
        prior = field + ' = "' + ORIGINAL_PACKAGE + '"'
        require(gradle.count(prior) == 1)
        gradle = gradle.replace(prior, field + ' = "' + package + '"')
    require(ORIGINAL_PACKAGE not in gradle)
    values[app_gradle] = gradle.encode("utf-8")
    activity = ("package " + package + "\n\n"
                "import io.flutter.embedding.android.FlutterActivity\n\n"
                "class MainActivity : FlutterActivity()\n").encode("utf-8")

    with _directory(private_parent, private=True) as parent:
        require(not os.listdir(parent))
        os.mkdir("app", 0o700, dir_fd=parent)
        app = os.open("app", DIRECTORY_FLAGS, dir_fd=parent)
        try:
            _private_directory(app)
            for relative, data in values.items():
                target = relative.removeprefix(QA) if relative.startswith(QA) else relative.removeprefix("apps/mobile/")
                _write(app, target, data)
            _write(app, "android/app/src/main/AndroidManifest.xml", MANIFEST.encode("utf-8"))
            _write(app, "android/app/src/main/res/values/styles.xml", STYLES.encode("utf-8"))
            _write(app, "android/app/src/main/kotlin/" + package.replace(".", "/") + "/MainActivity.kt", activity)
        finally:
            os.close(app)
        _write(parent, "qa-defines.json", (json.dumps(defines, sort_keys=True) + "\n").encode("ascii"))


def main():
    parser = argparse.ArgumentParser(description="Prepare an isolated Android HTTPS QA app only")
    parser.add_argument("--private-parent", required=True)
    parser.add_argument("--ca-parent", required=True)
    parser.add_argument("--run", required=True)
    parser.add_argument("--expected-ca-pin", required=True)
    args = parser.parse_args()
    try:
        stage(args.private_parent, args.ca_parent, args.run, args.expected_ca_pin)
    except (StageError, OSError, UnicodeError, ValueError):
        print("Mobile QA stage refused.")
        raise SystemExit(1) from None
    print("Isolated mobile QA app stage prepared; no build or connection.")


if __name__ == "__main__":
    main()
