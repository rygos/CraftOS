#!/usr/bin/env bash
# QA runner only. Use exact SDK from the isolated Android builder. No Gradle,
# Maven dependencies, product APK modifications, real user keys or hosts.
set -euo pipefail
umask 077
src=$(cd -- "$(dirname -- "$0")" && pwd)
: "${ANDROID_HOME:?pinned Android SDK required}"
: "${1:?private output directory required}"
mkdir -p "$1/classes" "$1/dex"
out=$(cd -- "$1" && pwd)
sdk="$ANDROID_HOME/platforms/android-36/android.jar"
tools="$ANDROID_HOME/build-tools/36.0.0"
[[ -f "$sdk" && -x "$tools/d8" && -x "$tools/aapt2" && -x "$tools/apksigner" ]]
javac -encoding UTF-8 -source 8 -target 8 -classpath "$sdk" -d "$out/classes" "$src/HintProbe.java"
"$tools/d8" --lib "$sdk" --min-api 28 --output "$out/dex" "$out/classes/de/craftos/qa/hintprobe/HintProbe.class"
"$tools/aapt2" link -I "$sdk" --manifest "$src/AndroidManifest.xml" -o "$out/probe-unsigned.apk"
python3 -B - "$out" <<'PY'
import sys,zipfile
from pathlib import Path
out=Path(sys.argv[1])
with zipfile.ZipFile(out/'probe-unsigned.apk','a') as apk:
    apk.write(out/'dex/classes.dex','classes.dex',compress_type=zipfile.ZIP_DEFLATED)
PY
"$tools/zipalign" -f 4 "$out/probe-unsigned.apk" "$out/probe-aligned.apk"
keytool -genkeypair -keystore "$out/probe.jks" -storepass changeit -keypass changeit -alias test -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=CraftOS Synthetic QA' >/dev/null 2>&1
"$tools/apksigner" sign --ks "$out/probe.jks" --ks-pass pass:changeit --key-pass pass:changeit --out "$out/probe.apk" "$out/probe-aligned.apk"
"$tools/apksigner" verify "$out/probe.apk"
# This key is disposable and contains no credentials or product signer.
rm -f -- "$out/probe.jks" "$out/probe-unsigned.apk" "$out/probe-aligned.apk"
