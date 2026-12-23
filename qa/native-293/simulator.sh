#!/usr/bin/env bash
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
# Give the initial OS boot a separate budget before the three launches.
if [[ "$1" = boot ]]; then
device=$(xcrun simctl list devices available -j | "$PY" -c '
import json,sys
options = [(k, d) for k,v in json.load(sys.stdin)["devices"].items()
           if k.endswith("iOS-18-5") for d in v if d["name"] == "iPhone 16"]
if not options:
    raise SystemExit("Required iOS 18.5 iPhone 16 simulator is unavailable")
runtime, dev = options[0]
print(runtime.split(".")[-1], dev["name"], file=sys.stderr)
print(dev["udid"])')
test -n "$device"
printf '%s' "$device" > "$RUNNER_TEMP/qa-sim-id"
echo "Waiting for isolated simulator"
xcrun simctl bootstatus "$device" -b > "$RUNNER_TEMP/simulator-boot.txt"
echo "Simulator ready"
exit 0
fi
test "$1" = run
device=$(cat "$RUNNER_TEMP/qa-sim-id")
test -n "$device"
installed=false
cleanup() {
  if [[ "$installed" = true ]]; then xcrun simctl uninstall "$device" de.craftos.craftosMobile >/dev/null 2>&1 || true; fi
  xcrun simctl shutdown "$device" >/dev/null 2>&1 || true
}
trap cleanup EXIT
test -s build/ios/iphonesimulator/Runner.app/PrivacyInfo.xcprivacy
plutil -lint build/ios/iphonesimulator/Runner.app/PrivacyInfo.xcprivacy
installed=true
cd ios
out="$RUNNER_TEMP/apple-test.txt"
if ! xcodebuild test -workspace Runner.xcworkspace -scheme Runner -configuration Debug \
    -destination "platform=iOS Simulator,id=$device" -parallel-testing-enabled NO \
    CODE_SIGNING_ALLOWED=NO -only-testing:RunnerTests > "$out" 2>&1; then
  grep -E 'Witness diagnostic (initial-delete|add|read|delete|absence)=(success|item-not-found|missing-entitlement|not-available|interaction-not-allowed|unimplemented|unexpected)|Witness diagnostic outcome=(negative-platform-capability|positive-simulator-only)' "$out" | cut -c1-160 || true
  grep -E ' error:|Test run with|failed after|Issue recorded|TEST FAILED|Testing failed|test host|No such module' "$out" | sed -E 's|/Users/[^ ]*|<file>|g' | cut -c1-180 | tail -12 || true
  exit 1
fi
grep -E 'Test run with|TEST SUCCEEDED|Test .* passed after|Test Case .* passed' "$out" | cut -c1-180 | tail -14
grep -q 'TEST SUCCEEDED' "$out"
grep -q 'continuousTime' "$out"
grep -q 'scopedRequest' "$out"
grep -q 'appIdentity' "$out"
grep -q 'backupExclusion' "$out"
grep -q 'unsecuredDevice' "$out"
grep -q 'continuityWitness' "$out"
grep -E 'Witness diagnostic (initial-delete|add|read|delete|absence)=(success|item-not-found|missing-entitlement|not-available|interaction-not-allowed|unimplemented|unexpected)|Witness diagnostic outcome=(negative-platform-capability|positive-simulator-only)' "$out" | cut -c1-160
grep -Eq 'Witness diagnostic outcome=(negative-platform-capability|positive-simulator-only)' "$out"
echo 'Runner tests included clock, backup flag, continuity witness and refusal without a protected key'
xcrun simctl uninstall "$device" de.craftos.craftosMobile
installed=false
echo 'Disposable iOS app uninstalled'
