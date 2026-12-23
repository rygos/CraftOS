#!/usr/bin/env bash
# Run only on a fresh GitHub-hosted Ubuntu runner with its prelicensed SDK.
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
export PATH="$ANDROID_HOME/platform-tools:$ANDROID_HOME/cmdline-tools/latest/bin:$ANDROID_HOME/emulator:$PATH"
test -c /dev/kvm || { echo 'KVM not available'; exit 1; }
df -h "$RUNNER_TEMP"
export ANDROID_USER_HOME="$RUNNER_TEMP/qa-android/.android"
export ANDROID_EMULATOR_HOME="$ANDROID_USER_HOME"
export ANDROID_AVD_HOME="$ANDROID_USER_HOME/avd"
if [[ "$1" = prepare ]]; then
  mkdir -p "$ANDROID_AVD_HOME"
  # Even the headless emulator binary links libpulse. Runner VM only.
  sudo -n apt-get -o Acquire::Retries=2 update -qq
  sudo -n apt-get -o Acquire::Retries=2 install --no-install-recommends -y libpulse0 acl
  image='system-images;android-34;default;x86_64'
  sdkmanager --install 'emulator' "$image" </dev/null > "$RUNNER_TEMP/sdk-install.txt"
  test -f "$ANDROID_HOME/system-images/android-34/default/x86_64/system.img"
  grep -E '^(Pkg.Revision|AndroidVersion.ApiLevel|SystemImage.Abi) *=' "$ANDROID_HOME/system-images/android-34/default/x86_64/source.properties"
  path="$ANDROID_AVD_HOME/craftos292.avd"
  avdmanager create avd -n craftos292 -k "$image" -d pixel -p "$path" </dev/null
  test -s "$path/config.ini" || { echo 'No virtual device configuration'; exit 1; }
  if [[ ! -s "$ANDROID_AVD_HOME/craftos292.ini" ]]; then
    # Some SDK managers register the device in the default directory instead.
    for base in "$HOME/.android/avd" "$HOME/.config/.android/avd"; do
      if [[ -f "$base/craftos292.ini" ]] && grep -qFx "path=$path" "$base/craftos292.ini"; then
        cp "$base/craftos292.ini" "$ANDROID_AVD_HOME/"
        break
      fi
    done
  fi
  test -s "$ANDROID_AVD_HOME/craftos292.ini" || { echo 'No matching AVD registration'; exit 1; }
  emulator -list-avds | grep -x craftos292
  exit 0
fi
test "$1" = run
# Restrict any temporary device access to this hosted runner user.
acl="$RUNNER_TEMP/kvm.acl"
installed=false
cleanup() {
  if [[ "$installed" = true ]]; then adb -s emulator-5554 uninstall de.craftos.craftos_mobile >/dev/null 2>&1 || true; fi
  adb -s emulator-5554 emu kill >/dev/null 2>&1 || true
  if [[ -s "$acl" ]]; then sudo -n setfacl --restore="$acl"; fi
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
export ANDROID_SERIAL=emulator-5554
"$ANDROID_HOME/emulator/emulator" -avd craftos292 -port 5554 -no-window \
  -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on \
  -cores 2 -memory 2048 -camera-back none -camera-front none > "$RUNNER_TEMP/avd.log" 2>&1 &
process=$!
for _ in {1..120}; do
  if ! kill -0 "$process" 2>/dev/null; then
    grep -Ei '^(ERROR|FATAL|unknown option|PANIC)' "$RUNNER_TEMP/avd.log" | head -5 || true
    exit 1
  fi
  if [[ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" == 1 ]]; then break; fi
  sleep 2
done
test "$(adb shell getprop sys.boot_completed | tr -d '\r')" = 1
test "$(adb shell getprop ro.build.version.sdk | tr -d '\r')" = 34
test "$(adb shell getprop ro.product.cpu.abi | tr -d '\r')" = x86_64
echo "Android API 34 x86_64 booted with KVM"
adb shell "command -v mkfifo >/dev/null"
adb install -t build/app/outputs/flutter-apk/app-debug.apk
installed=true
"$PY" -B "$PROOF/tests/integration/mobile_queue_runtime.py" android
adb uninstall de.craftos.craftos_mobile >/dev/null
installed=false
echo 'Disposable Android probe uninstalled'
