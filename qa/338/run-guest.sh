#!/usr/bin/env bash
set -euo pipefail
umask 077
export HOME=/home/mobile
[[ -r /dev/kvm && -w /dev/kvm ]]
emulator -accel-check
[[ -S /wire/backend.sock && -r /tmp/run-ca.pem ]] 
python3 -B /opt/relay.py guest &
relay=$!
emu=
cleanup() {
  local rc=$?
  trap - EXIT
  [[ -z $emu ]] || kill -TERM "$emu" 2>/dev/null || true
  kill -TERM "$relay" 2>/dev/null || true
  adb kill-server >/dev/null 2>&1 || true
  wait || true
  exit "$rc"
}
trap cleanup EXIT
printf 'no\n' | avdmanager create avd -n topology-probe -k 'system-images;android-34;default;x86_64' -d pixel
adb start-server
emulator -avd topology-probe -port 5554 -no-window -no-audio -no-snapshot -no-boot-anim -no-metrics -gpu swiftshader -accel on -cores 2 -memory 2048 -camera-back none -camera-front none >/tmp/emulator.log 2>&1 &
emu=$!
for i in {1..150}; do
  kill -0 "$emu" "$relay"
  [[ $(adb -s emulator-5554 shell getprop sys.boot_completed 2>/dev/null | tr -d '\r' || true) != 1 ]] || break
  sleep 2
done
[[ $(adb -s emulator-5554 shell getprop sys.boot_completed | tr -d '\r') == 1 ]]
[[ $(adb -s emulator-5554 shell getprop ro.build.version.sdk | tr -d '\r') == 34 ]]
[[ $(adb -s emulator-5554 shell getprop ro.product.cpu.abi | tr -d '\r') == x86_64 ]]
echo 'Actual isolated Android API34 x86_64 guest'
adb -s emulator-5554 push /tmp/run-ca.pem /data/local/tmp/craftos-topology-ca.pem
adb -s emulator-5554 push /opt/topology/probe.jar /data/local/tmp/craftos-topology.jar
adb -s emulator-5554 shell 'CLASSPATH=/data/local/tmp/craftos-topology.jar app_process /system/bin Probe'
