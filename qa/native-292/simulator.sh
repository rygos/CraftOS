#!/usr/bin/env bash
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
# Select an available iPhone on the default Xcode runtime.
device=$(xcrun simctl list devices available -j | "$PY" -c '
import json,sys
options = [(k, d) for k,v in json.load(sys.stdin)["devices"].items()
           if "iOS-" in k for d in v if d["name"].startswith("iPhone")]
runtime, dev = next((p for p in options if p[0].endswith("iOS-18-5")), options[0])
print(runtime.split(".")[-1], dev["name"], file=sys.stderr)
print(dev["udid"])')
test -n "$device"
installed=false
cleanup() {
  if [[ "$installed" = true ]]; then xcrun simctl uninstall "$device" de.craftos.craftosMobile >/dev/null 2>&1 || true; fi
  xcrun simctl shutdown "$device" >/dev/null 2>&1 || true
}
trap cleanup EXIT
xcrun simctl bootstatus "$device" -b > "$RUNNER_TEMP/simulator-boot.txt"
xcrun simctl install "$device" build/ios/iphonesimulator/Runner.app
installed=true
"$PY" -B "$PROOF/tests/integration/mobile_queue_runtime.py" ios "$device"
xcrun simctl uninstall "$device" de.craftos.craftosMobile
installed=false
echo 'Disposable iOS probe uninstalled'
