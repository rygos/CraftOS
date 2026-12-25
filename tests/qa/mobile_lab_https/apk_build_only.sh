#!/usr/bin/env bash
# Executed only by the disposable SDK build-only container.
set -euo pipefail
umask 077
test "$(id -u)" = 1654
test "$(id -g)" = 1654
test "$ANDROID_HOME" = /opt/android
test "$ANDROID_SDK_ROOT" = /opt/android
test "$JAVA_HOME" = /usr/lib/jvm/java-17-openjdk-amd64
root=/workspace/input
test -d "$root" && test -O "$root" && test ! -L "$root"
cd "$root/app"
mkdir -m 700 "$root/logs" "$root/pub-cache" "$root/gradle-cache" "$root/tmp"
export TMPDIR="$root/tmp" PUB_CACHE="$root/pub-cache" GRADLE_USER_HOME="$root/gradle-cache"
export PUB_HOSTED_URL=https://pub.dev FLUTTER_STORAGE_BASE_URL=https://storage.googleapis.com
export CI=true FLUTTER_SUPPRESS_ANALYTICS=true
unset CRAFTOS_QA_RUN CRAFTOS_QA_CA_PEM_B64 CRAFTOS_QA_CA_SHA256
# Capture every original staged regular file before any Flutter command.
# The already reviewed host stage archive contains exactly 16 source files.
test -z "$(find . -type l -print -quit)"
find . -type f -print0 > "$root/logs/staged-files"
mapfile -d '' -t staged_files < <(sort -z "$root/logs/staged-files")
test "${#staged_files[@]}" = 16
test -f "$root/qa-defines.json" && test ! -L "$root/qa-defines.json"
sha256sum -- "${staged_files[@]}" "$root/qa-defines.json" > "$root/logs/staged-original.sha256"
test "$(wc -l < "$root/logs/staged-original.sha256")" = 17
# Keep the sole deliberately transformed input separate. All 15 other
# original app files and the defines file must retain their original bytes.
test "$(awk '$2 == "./android/gradle.properties" { n++ } END { print n+0 }' "$root/logs/staged-original.sha256")" = 1
awk '$2 != "./android/gradle.properties"' "$root/logs/staged-original.sha256" > "$root/logs/staged-unchanged.sha256"
test "$(wc -l < "$root/logs/staged-unchanged.sha256")" = 16
cp -- android/gradle.properties "$root/logs/gradle.properties.original"
logged() {
  local label=$1 status=0
  shift
  "$@" > "$root/logs/$label.log" 2>&1 || status=$?
  printf 'QA_STAGE_%s=%d\n' "$label" "$status"
  return "$status"
}
test "$(command -v flutter)" = /opt/flutter/flutter/bin/flutter
test "$(command -v java)" = "$JAVA_HOME/bin/java" || test "$(readlink -f "$(command -v java)")" = "$JAVA_HOME/bin/java"
logged java java -version
grep -Eq 'openjdk version "17\.' "$root/logs/java.log"
logged flutter flutter --suppress-analytics --version --machine
python3 -I - "$root/logs/flutter.log" <<'PY'
import json
import sys
with open(sys.argv[1], encoding="utf-8") as file:
    version = json.load(file)
if (version.get("frameworkVersion"), version.get("dartSdkVersion"), version.get("channel")) != ("3.50.3", "3.14.3", "stable"):
    sys.exit(1)
PY
# Original SDK installer checked all archive sizes/hashes and revisions.
for entry in build-tools/36.0.0 cmdline-tools/24.0 platform-tools emulator system-images/android-34/default/x86_64; do
  test -f "$ANDROID_HOME/$entry/source.properties"
done
test -x "$ANDROID_HOME/build-tools/36.0.0/aapt2"
test -x "$ANDROID_HOME/build-tools/36.0.0/apksigner"
test -x "$ANDROID_HOME/cmdline-tools/24.0/bin/apkanalyzer"
# Flutter normally injects the exact wrapper from its verified cache. Copy
# only the Unix script and jar from the same pinned cache before execution.
wrapper=/opt/flutter/flutter/bin/cache/artifacts/gradle_wrapper
test -f "$wrapper/gradlew" && test ! -L "$wrapper/gradlew"
test -f "$wrapper/gradle/wrapper/gradle-wrapper.jar" && test ! -L "$wrapper/gradle/wrapper/gradle-wrapper.jar"
test ! -e android/gradlew && test ! -L android/gradlew
test ! -e android/gradle/wrapper/gradle-wrapper.jar && test ! -L android/gradle/wrapper/gradle-wrapper.jar
install -m 0700 "$wrapper/gradlew" android/gradlew
install -m 0600 "$wrapper/gradle/wrapper/gradle-wrapper.jar" android/gradle/wrapper/gradle-wrapper.jar
cmp -s "$wrapper/gradlew" android/gradlew
cmp -s "$wrapper/gradle/wrapper/gradle-wrapper.jar" android/gradle/wrapper/gradle-wrapper.jar
properties=android/gradle/wrapper/gradle-wrapper.properties
test "$(grep -c '^distributionUrl=' "$properties")" = 1
test "$(grep -c '^distributionSha256Sum=' "$properties")" = 1
grep -Fxq 'distributionUrl=https\://services.gradle.org/distributions/gradle-9.5.0-all.zip' "$properties"
grep -Fxq 'distributionSha256Sum=a3c4ba4aca8f0075688b9c5b18939fd28e8cb4357c227da5c1d9f38343791439' "$properties"
# Confirm all original bytes before modifying the sole allowed property
# file, then independently construct and hash its exact expected new bytes.
sha256sum --strict --check "$root/logs/staged-original.sha256" > "$root/logs/pre-guard-integrity.log"
cmp -s android/gradle.properties "$root/logs/gradle.properties.original"
test "$(grep -c '^android.builder.sdkDownload=' android/gradle.properties || true)" = 0
cat "$root/logs/gradle.properties.original" > "$root/logs/gradle.properties.expected"
printf '\nandroid.builder.sdkDownload=false\n' >> "$root/logs/gradle.properties.expected"
sha256sum "$root/logs/gradle.properties.expected" > "$root/logs/gradle-guard.sha256"
# Identical append to the existing SDK recipe, no other property change.
printf '\nandroid.builder.sdkDownload=false\n' >> android/gradle.properties
stage_integrity() {
  local path
  for path in "${staged_files[@]}"; do
    test -f "$path" && test ! -L "$path" &&
      test "$(realpath -- "$path")" = "$(pwd -P)/${path#./}" || return 1
  done
  test -f "$root/qa-defines.json" && test ! -L "$root/qa-defines.json" &&
    test "$(realpath -- "$root/qa-defines.json")" = "$root/qa-defines.json" || return 1
  sha256sum --strict --check "$root/logs/staged-unchanged.sha256" &&
    sha256sum --strict --check "$root/logs/gradle-guard.sha256" &&
    cmp -s android/gradle.properties "$root/logs/gradle.properties.expected"
}
stage_integrity > "$root/logs/pre-build-integrity.log"
logged pub-get flutter --suppress-analytics pub get --enforce-lockfile
logged analyzer flutter --suppress-analytics analyze --no-pub
logged apk-build flutter --suppress-analytics build apk --debug --no-pub --dart-define-from-file="$root/qa-defines.json"
logged stage-integrity stage_integrity
cmp -s "$wrapper/gradlew" android/gradlew
cmp -s "$wrapper/gradle/wrapper/gradle-wrapper.jar" android/gradle/wrapper/gradle-wrapper.jar
grep -Fxq 'android.builder.sdkDownload=false' android/gradle.properties
# No apk install, no emulator/adb/KVM, no certificate trust action.
python3 -I "$root/inspect_apk.py" build/app/outputs/flutter-apk/app-debug.apk "$root/qa-defines.json"
