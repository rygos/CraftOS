#!/usr/bin/env bash
# Exact runtime SDK and fresh KVM emulator, only on the owned hosted runner.
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
test "$GITHUB_REPOSITORY" = rygos/CraftOS
test "$GITHUB_REF" = refs/heads/test/p06-03-native-attendance
host_sdk="$ANDROID_HOME"
export ANDROID_HOME="$RUNNER_TEMP/qa359-sdk"
export ANDROID_SDK_ROOT="$ANDROID_HOME"
export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/cmdline-tools/24.0/bin:$ANDROID_HOME/emulator:$PATH"
test -c /dev/kvm
df -h "$RUNNER_TEMP"
export ANDROID_USER_HOME="$RUNNER_TEMP/qa359-android/.android"
export ANDROID_EMULATOR_HOME="$ANDROID_USER_HOME"
export ANDROID_AVD_HOME="$ANDROID_USER_HOME/avd"
if [[ "$1" = prepare ]]; then
  mkdir -p "$ANDROID_AVD_HOME"
  # Host packages in this disposable runner only; no user-host changes.
  sudo -n apt-get -o Acquire::Retries=2 update -qq
  sudo -n apt-get -o Acquire::Retries=2 install --no-install-recommends -y libpulse0 acl
  test ! -e "$ANDROID_HOME"
  test -d "$host_sdk/licenses"
  mkdir -p "$ANDROID_HOME"
  cp -a "$host_sdk/licenses" "$ANDROID_HOME/licenses"
  lab="$GITHUB_WORKSPACE/product/infrastructure/mobile-lab"
  scratch=$(mktemp -d "$RUNNER_TEMP/qa359-sdk.XXXXXX")
  trap 'rm -rf -- "$scratch"' EXIT
  "$PY" - "$lab" "$scratch" <<'PYSDK'
import json, sys
from pathlib import Path
src, target = map(Path, sys.argv[1:])
expected = {"cmdline-tools/24.0", "platform-tools", "emulator",
            "system-images/android-34/default/x86_64"}
rows = [line for line in (src/"sdk.lock").read_text().splitlines()
        if line.split()[2] in expected]
assert len(rows) == len(expected) and {x.split()[2] for x in rows} == expected
metadata = json.loads((src/"sdk-metadata.json").read_text())
metadata["packages"] = [p for p in metadata["packages"] if p["path"].replace(";", "/") in expected]
assert len(metadata["packages"]) == len(expected)
(target/"sdk.lock").write_text("\n".join(rows)+"\n")
(target/"sdk-metadata.json").write_text(json.dumps(metadata))
PYSDK
  while read -r sha size dest archive revision; do
    curl -q --proto '=https' --proto-redir '=https' -fSL --retry 2 --connect-timeout 20 --max-time 600 \
      -o "$scratch/archive.zip" "https://dl.google.com/android/repository/$archive"
    [[ $(stat -c %s "$scratch/archive.zip") == "$size" ]]
    printf '%s  %s\n' "$sha" "$scratch/archive.zip" | sha1sum --strict --check
    mkdir "$scratch/unpacked"
    unzip -q "$scratch/archive.zip" -d "$scratch/unpacked"
    shopt -s dotglob nullglob
    roots=("$scratch/unpacked"/*)
    [[ ${#roots[@]} == 1 && -d ${roots[0]} ]]
    mkdir -p "$ANDROID_HOME/$(dirname "$dest")"
    mv "${roots[0]}" "$ANDROID_HOME/$dest"
    actual=$(sed -n 's/^Pkg.Revision[[:space:]]*=[[:space:]]*//p' "$ANDROID_HOME/$dest/source.properties" | tr -d '\r')
    [[ "$actual" == "$revision" ]]
    rm "$scratch/archive.zip"; rmdir "$scratch/unpacked"
  done < "$scratch/sdk.lock"
  "$PY" -B "$lab/sdk_metadata.py" "$ANDROID_HOME" "$scratch/sdk.lock" "$scratch/sdk-metadata.json"
  image='system-images;android-34;default;x86_64'
  test -f "$ANDROID_HOME/system-images/android-34/default/x86_64/system.img"
  props="$ANDROID_HOME/system-images/android-34/default/x86_64/source.properties"
  grep -Eq '^AndroidVersion.ApiLevel[[:space:]]*=[[:space:]]*34[[:space:]]*$' "$props"
  grep -Eq '^SystemImage.Abi[[:space:]]*=[[:space:]]*x86_64[[:space:]]*$' "$props"
  grep -Eq '^SystemImage.TagId[[:space:]]*=[[:space:]]*default[[:space:]]*$' "$props"
  grep -E '^(Pkg.Revision|AndroidVersion.ApiLevel|SystemImage.Abi) *=' "$props"
  path="$ANDROID_AVD_HOME/craftos359.avd"
  printf 'no\n' | avdmanager create avd -n craftos359 -k "$image" -d pixel -p "$path"
  test -s "$path/config.ini"
  if [[ ! -s "$ANDROID_AVD_HOME/craftos359.ini" ]]; then
    for base in "$HOME/.android/avd" "$HOME/.config/.android/avd"; do
      if [[ -f "$base/craftos359.ini" ]] && grep -qFx "path=$path" "$base/craftos359.ini"; then
        cp "$base/craftos359.ini" "$ANDROID_AVD_HOME/"
        break
      fi
    done
  fi
  test -s "$ANDROID_AVD_HOME/craftos359.ini"
  emulator -list-avds | grep -x craftos359
  exit 0
fi
test "$1" = run
acl="$RUNNER_TEMP/qa359-kvm.acl"
installed=false
process=
own_avd() {
  [[ $(adb -s emulator-5554 emu avd name 2>/dev/null | sed -n '1p' | tr -d '\r') == craftos359 ]]
}
cleanup() {
  local rc=$?
  trap - EXIT
  if [[ "$installed" = true ]] && own_avd; then
    adb -s emulator-5554 uninstall de.craftos.craftos_mobile >/dev/null 2>&1 || rc=1
  elif [[ "$installed" = true ]]; then
    echo 'Unverifiable QA app ownership during cleanup'; rc=1
  fi
  if [[ -n "$process" ]]; then
    if own_avd; then adb -s emulator-5554 emu kill >/dev/null 2>&1 || true; fi
    for _ in {1..20}; do kill -0 "$process" 2>/dev/null || break; sleep 1; done
    if kill -0 "$process" 2>/dev/null; then kill "$process"; fi
    wait "$process" || true
  fi
  if [[ -s "$acl" ]]; then sudo -n setfacl --restore="$acl" || rc=1; fi
  exit "$rc"
}
trap cleanup EXIT
if [[ ! -r /dev/kvm || ! -w /dev/kvm ]]; then
  getfacl --absolute-names /dev/kvm > "$acl"
  sudo -n setfacl -m "u:$(id -u):rw" /dev/kvm
fi
test -r /dev/kvm
test -w /dev/kvm
emulator -version | sed -n '1,2p'
"$ANDROID_HOME/emulator/emulator" -accel-check
adb start-server
! adb devices | grep -Eq '^emulator-5554[[:space:]]'
export ANDROID_SERIAL=emulator-5554
"$ANDROID_HOME/emulator/emulator" -avd craftos359 -port 5554 -no-window \
  -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on \
  -cores 2 -memory 2048 -camera-back none -camera-front none > "$RUNNER_TEMP/qa359-avd.log" 2>&1 &
process=$!
for _ in {1..180}; do
  if ! kill -0 "$process" 2>/dev/null; then
    echo 'Owned emulator process exited before boot'
    exit 1
  fi
  if [[ "$(adb -s emulator-5554 shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" == 1 ]]; then break; fi
  sleep 2
done
own_avd
test "$(adb shell getprop sys.boot_completed | tr -d '\r')" = 1
test "$(adb shell getprop ro.build.version.sdk | tr -d '\r')" = 34
test "$(adb shell getprop ro.product.cpu.abi | tr -d '\r')" = x86_64
echo "Android API 34 x86_64 booted with KVM"
adb install -t build/app/outputs/flutter-apk/app-debug.apk
installed=true
cd "$GITHUB_WORKSPACE/product"
"$PY" -B "$PROOF/qa/native-359/driver.py"
own_avd
adb uninstall de.craftos.craftos_mobile >/dev/null
installed=false
echo 'Disposable Android probe uninstalled'
