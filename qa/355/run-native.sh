#!/usr/bin/env bash
# One isolated headless KVM guest; baseline and exact corrected app freshly installed.
set -euo pipefail
umask 077
export HOME=/home/mobile
emu=
cleanup() {
  local rc=$?
  trap - EXIT
  trap '' TERM INT
  adb -s emulator-5554 uninstall de.craftos.qa.hintprobe >/dev/null 2>&1 || true
  adb -s emulator-5554 uninstall de.craftos.craftos_mobile >/dev/null 2>&1 || true
  [[ -z $emu ]] || kill -TERM "$emu" 2>/dev/null || true
  adb kill-server >/dev/null 2>&1 || true
  for i in {1..5}; do [[ -z $emu ]] || kill -0 "$emu" 2>/dev/null || break; sleep 1; done
  [[ -z $emu ]] || kill -KILL "$emu" 2>/dev/null || true
  wait || true
  exit "$rc"
}
trap cleanup EXIT
trap 'exit 143' TERM
trap 'exit 130' INT
[[ -r /dev/kvm && -w /dev/kvm ]]
emulator -accel-check
[[ $(sha256sum /opt/app.apk | cut -d' ' -f1) == "$(cat /opt/baseline.sha256)" ]]
[[ $(sha256sum /opt/corrected.apk | cut -d' ' -f1) != "$(cat /opt/baseline.sha256)" ]]
sha256sum /opt/app.apk /opt/corrected.apk /opt/probe.apk
printf 'no\n' | avdmanager create avd -n craftos-native-hint -k 'system-images;android-34;default;x86_64' -d pixel
config="$HOME/.android/avd/craftos-native-hint.avd/config.ini"
sed -i '/^hw.lcd.width=/d; /^hw.lcd.height=/d; /^hw.lcd.density=/d; /^showDeviceFrame=/d; /^hw.keyboard=/d' "$config"
printf '\nhw.lcd.width=720\nhw.lcd.height=1280\nhw.lcd.density=320\nshowDeviceFrame=no\nhw.keyboard=yes\n' >> "$config"
adb start-server
emulator -avd craftos-native-hint -port 5554 -no-window -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on -cores 2 -memory 2048 -camera-back none -camera-front none -no-skin >"$HOME/emulator.log" 2>&1 &
emu=$!
for i in {1..300}; do
  kill -0 "$emu"
  if [[ $(adb -s emulator-5554 shell getprop sys.boot_completed 2>/dev/null | tr -d '\r' || true) == 1 ]]; then break; fi
  sleep 2
done
[[ $(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r') == 1 ]]
[[ $(adb -s emulator-5554 shell getprop ro.build.version.sdk | tr -d '\r') == 34 ]]
[[ $(adb -s emulator-5554 shell getprop ro.product.cpu.abi | tr -d '\r') == x86_64 ]]
echo 'Actual isolated KVM API34 x86_64 boot complete.'
adb -s emulator-5554 shell wm dismiss-keyguard
# Keep the ordinary lab hardware keyboard layout; observe the native IME connection metadata.
adb -s emulator-5554 shell settings put secure show_ime_with_hard_keyboard 0
adb -s emulator-5554 install -t /opt/probe.apk
run_variant() {
  local variant=$1 apk=$2 output="$HOME/$1.probe" rc=0
  echo "BEGIN variant=$variant"
  adb -s emulator-5554 install -t "$apk" || return 10
  adb -s emulator-5554 shell am start -W -n de.craftos.craftos_mobile/.MainActivity >"$HOME/activity-result" || return 11
  grep -q 'Status: ok' "$HOME/activity-result" || return 12
  timeout --kill-after=5 180 adb -s emulator-5554 shell am instrument -w -r de.craftos.qa.hintprobe/.HintProbe >"$output" 2>&1 || rc=$?
  # Only synthetic fixed probe evidence, not raw UI contents or instrumentation internals.
  tr -d '\r' <"$output" | grep -E '^(FIELD phase=|FIELD_COUNT=|IME index=|IME_ENTER index=|PROBE structural=|INSTRUMENTATION_CODE:)' || true
  adb -s emulator-5554 shell am force-stop de.craftos.craftos_mobile || return 13
  adb -s emulator-5554 uninstall de.craftos.craftos_mobile || return 14
  [[ -z $(adb -s emulator-5554 shell pm path de.craftos.craftos_mobile 2>/dev/null || true) ]] || return 15
  echo "END variant=$variant"
  [[ $rc == 0 ]] && grep -q '^PROBE structural=pass labels=15 ' "$output" && grep -q 'INSTRUMENTATION_CODE: -1' "$output"
}
base=0
fix=0
run_variant baseline /opt/app.apk || base=$?
run_variant corrected /opt/corrected.apk || fix=$?
[[ $base == 0 && $fix == 0 ]] || { echo "Both structural workflows required: baseline=$base corrected=$fix"; exit 1; }
# Classify native editable label coverage without treating a missing baseline
# label as infrastructure failure. Both independent structural workflows passed.
for variant in baseline corrected; do
  tr -d '\r' <"$HOME/$variant.probe" | grep -E '^PROBE structural=pass labels=15 missing=[0-9]+ duplicates=[0-9]+ ime_observed=[0-3] ime_enter=[0-3] of=3$' | sed "s/^/SUMMARY $variant /"
done
adb -s emulator-5554 uninstall de.craftos.qa.hintprobe
echo 'QA applications removed; no product APK or UI content exported.'
