#!/usr/bin/env bash
set -euo pipefail
umask 077
export HOME=/home/mobile
vnc= emu= wm=
shutdown() {
  local rc=$? pid
  trap - EXIT
  trap '' TERM INT
  for pid in "$emu" "$wm" "$vnc"; do
    [[ -z $pid ]] || kill -TERM "$pid" 2>/dev/null || true
  done
  adb kill-server >/dev/null 2>&1 || true
  for i in {1..3}; do
    local alive=no
    for pid in "$emu" "$wm" "$vnc"; do
      if [[ -n $pid ]] && kill -0 "$pid" 2>/dev/null; then alive=yes; fi
    done
    [[ $alive == yes ]] || break
    sleep 1
  done
  for pid in "$emu" "$wm" "$vnc"; do
    [[ -z $pid ]] || kill -KILL "$pid" 2>/dev/null || true
  done
  wait || true
  exit "$rc"
}
trap shutdown EXIT
trap 'exit 143' TERM
trap 'exit 130' INT
[[ -r /dev/kvm && -w /dev/kvm ]]
emulator -accel-check
password=$(openssl rand -base64 6)
printf '%s\n' "$password" > "$HOME/view-password"
printf '%s\n' "$password" | tigervncpasswd -f > "$HOME/.vnc-password"
unset password
Xtigervnc :99 -rfbport -1 -rfbunixpath /view/vnc.sock -rfbunixmode 0600 -SecurityTypes VncAuth -PasswordFile "$HOME/.vnc-password" -AcceptCutText=0 -SendCutText=0 -geometry 1024x1440 -depth 24 -nolisten tcp -ac &
vnc=$!
for i in {1..30}; do xdpyinfo >/dev/null 2>&1 && break; kill -0 "$vnc"; sleep 1; done
xdpyinfo >/dev/null
openbox &
wm=$!
printf 'no\n' | avdmanager create avd -n craftos-lab -k 'system-images;android-34;default;x86_64' -d pixel
config="$HOME/.android/avd/craftos-lab.avd/config.ini"
sed -i '/^hw.lcd.width=/d; /^hw.lcd.height=/d; /^hw.lcd.density=/d; /^showDeviceFrame=/d; /^hw.keyboard=/d' "$config"
printf '\nhw.lcd.width=720\nhw.lcd.height=1280\nhw.lcd.density=320\nshowDeviceFrame=no\nhw.keyboard=yes\n' >> "$config"
adb start-server
emulator -avd craftos-lab -port 5554 -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on -cores 2 -memory 2048 -camera-back none -camera-front none -no-skin &
emu=$!
for i in {1..300}; do
  kill -0 "$emu" "$vnc"
  if [[ $(adb -s emulator-5554 shell getprop sys.boot_completed 2>/dev/null | tr -d '\r' || true) == 1 ]]; then break; fi
  sleep 2
done
[[ $(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r') == 1 ]] || { echo 'Android boot did not complete' >&2; exit 1; }
[[ $(adb -s emulator-5554 shell getprop ro.build.version.sdk | tr -d '\r') == 34 ]]
[[ $(adb -s emulator-5554 shell getprop ro.product.cpu.abi | tr -d '\r') == x86_64 ]]
adb -s emulator-5554 install -t /opt/app.apk
adb -s emulator-5554 shell wm dismiss-keyguard
adb -s emulator-5554 shell am start -W -n de.craftos.craftos_mobile/.MainActivity | tee "$HOME/activity-result"
grep -q 'Status: ok' "$HOME/activity-result"
foreground() {
  local activity
  activity=$(adb -s emulator-5554 shell dumpsys activity activities) || return 1
  grep -Eq '(mResumedActivity|topResumedActivity).*de\.craftos\.craftos_mobile/(\.MainActivity|de\.craftos\.craftos_mobile\.MainActivity)' <<< "$activity"
}
for i in {1..20}; do
  kill -0 "$emu" "$vnc"
  if foreground; then break; fi
  sleep 1
done
foreground || { echo 'CraftOS activity is not in the foreground' >&2; exit 1; }
visible() {
  local ui
  adb -s emulator-5554 shell uiautomator dump /data/local/tmp/craftos-lab-ui.xml >/dev/null || return 1
  ui=$(adb -s emulator-5554 shell cat /data/local/tmp/craftos-lab-ui.xml) || return 1
  grep -q 'Systemstatus' <<< "$ui"
}
for i in {1..6}; do
  if visible; then break; fi
  sleep 2
done
visible && foreground || { echo 'CraftOS status screen is not visible' >&2; exit 1; }
touch "$HOME/app-ready"
while kill -0 "$emu" "$vnc" 2>/dev/null; do sleep 2; done
exit 1
