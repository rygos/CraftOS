#!/usr/bin/env bash
# Run only on a fresh GitHub-hosted Ubuntu runner with its prelicensed SDK.
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/emulator:$PATH"
test -c /dev/kvm || { echo 'KVM not available'; exit 1; }
df -h "$RUNNER_TEMP"
image='system-images;android-34;default;x86_64'
sdkmanager --install 'emulator' "$image" </dev/null > "$RUNNER_TEMP/sdk-install.txt"
test -f "$ANDROID_HOME/system-images/android-34/default/x86_64/system.img"
grep -E '^(Pkg.Revision|AndroidVersion.ApiLevel|SystemImage.Abi) *=' "$ANDROID_HOME/system-images/android-34/default/x86_64/source.properties"
printf 'no\n' | avdmanager create avd -n craftos284 -k "$image" >/dev/null
emulator -version | sed -n '1,2p'
# Keep the user and home. Where necessary select only the runner's KVM group
# for this process. No changes to devices, users or global ACLs.
run=()
if [[ ! -r /dev/kvm || ! -w /dev/kvm ]]; then
  if [[ "$(stat -c %G /dev/kvm)" == kvm ]] && sudo -n -u "$(id -un)" -g kvm test -w /dev/kvm; then
    run=(sudo -n -u "$(id -un)" -g kvm env "ANDROID_HOME=$ANDROID_HOME" "HOME=$HOME")
  else
    echo 'KVM not accessible to this runner'
    exit 1
  fi
fi
"${run[@]}" "$ANDROID_HOME/emulator/emulator" -accel-check
adb start-server
export ANDROID_SERIAL=emulator-5554
cleanup() {
  adb emu kill >/dev/null 2>&1 || true
}
trap cleanup EXIT
"${run[@]}" "$ANDROID_HOME/emulator/emulator" -avd craftos284 -port 5554 -no-window \
  -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on \
  -cores 2 -memory 2048 -camera-back none -camera-front none > "$RUNNER_TEMP/avd.log" 2>&1 &
process=$!
for _ in {1..120}; do
  if ! kill -0 "$process" 2>/dev/null; then
    grep -Ei '^(ERROR|FATAL)' "$RUNNER_TEMP/avd.log" | head -5 || true
    exit 1
  fi
  if [[ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" == 1 ]]; then break; fi
  sleep 2
done
test "$(adb shell getprop sys.boot_completed | tr -d '\r')" = 1
test "$(adb shell getprop ro.build.version.sdk | tr -d '\r')" = 34
test "$(adb shell getprop ro.product.cpu.abi | tr -d '\r')" = x86_64
echo "Android API 34 x86_64 booted with KVM"
adb install -t build/app/outputs/flutter-apk/app-debug.apk
"$PY" "$PROOF/runtime.py" android
