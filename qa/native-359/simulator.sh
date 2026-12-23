#!/usr/bin/env bash
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
test "$GITHUB_REPOSITORY" = rygos/CraftOS
test "$GITHUB_REF" = refs/heads/test/p06-03-native-attendance-ios
test "$(uname -m)" = x86_64
phase() { printf '%s %s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')" "$1"; }
phase 'Create fresh hosted simulator'
# Create and delete only our own fresh standard hosted simulator.
selection=$(xcrun simctl list -j | python3 -c '
import json,sys
data=json.load(sys.stdin)
runtimes=[v for v in data["runtimes"] if v.get("isAvailable") and "iOS" in v["name"]]
runtime=next((v for v in runtimes if v["name"]=="iOS 18.5"),runtimes[0])
types=[v for v in data["devicetypes"] if v["name"]=="iPhone 16"]
assert len(types)==1
print(types[0]["identifier"],runtime["identifier"])
')
read -r type runtime <<< "$selection"
[[ $type == com.apple.CoreSimulator.SimDeviceType.iPhone-16 && $runtime == com.apple.CoreSimulator.SimRuntime.iOS-* ]]
device=$(xcrun simctl create "CraftOS attendance QA $GITHUB_RUN_ID" "$type" "$runtime")
[[ $device =~ ^[0-9A-Fa-f-]{36}$ ]]
cleanup() {
  xcrun simctl shutdown "$device" >/dev/null 2>&1 || true
  xcrun simctl delete "$device"
}
trap cleanup EXIT
phase 'Boot fresh hosted simulator'
xcrun simctl boot "$device"
xcrun simctl bootstatus "$device" -b > "$RUNNER_TEMP/qa359-ios-boot.txt"
phase 'Simulator boot complete'
test -s build/ios/iphonesimulator/Runner.app/Runner
plutil -lint build/ios/iphonesimulator/Runner.app/PrivacyInfo.xcprivacy
out="$RUNNER_TEMP/qa359-xcode.txt"
xc="$RUNNER_TEMP/Attendance.xcresult"
# Target the actual new parser/codec/negative-key cases plus unchanged
# safe baseline cases. The separate positive Keychain continuityWitness
# previously failed on unsigned hosted Intel simulator; it is not claimed
# here and remains intact in product for physical signed-device acceptance.
cases=(attendanceFixedDomainAndClock attendanceWitnessOwnsBytesFromExternalBuffer
       attendanceStrictParser attendanceCodecTypedInput attendanceMissingProfileNeverCreates
       unsecuredDevice continuousTime scopedRequest backupExclusion appIdentity)
selectors=()
for name in "${cases[@]}"; do
  selectors+=("-only-testing:RunnerTests/RunnerTests/$name()")
done
phase 'Begin exact ten-case xcodebuild test'
if ! xcodebuild test -workspace ios/Runner.xcworkspace -scheme Runner -configuration Debug \
    -destination "platform=iOS Simulator,id=$device" -parallel-testing-enabled NO \
    CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO "${selectors[@]}" \
    -resultBundlePath "$xc" > "$out" 2>&1; then
  phase 'xcodebuild test failed'
  # Print fixed diagnostics, never raw build/test text or test values.
  if grep -Eq ' error:|No such module' "$out"; then echo 'Compiler diagnostic present'; fi
  if grep -Eq 'TEST FAILED|Testing failed' "$out"; then echo 'Xcode test failure marker present'; fi
  for name in "${cases[@]}"; do
    if grep -Eq "Test $name\\(\\) failed after" "$out"; then printf 'Failed selected test: %s\n' "$name"; fi
    if grep -Eq "Test $name\\(\\) passed after" "$out"; then printf 'Passed selected test: %s\n' "$name"; fi
  done
  exit 1
fi
phase 'xcodebuild exit successful; require exact result bundle'
grep -q 'TEST SUCCEEDED' "$out"
xcrun xcresulttool get test-results tests --path "$xc" | python3 -c '
import json,sys
expected={"attendanceFixedDomainAndClock","attendanceWitnessOwnsBytesFromExternalBuffer",
          "attendanceStrictParser","attendanceCodecTypedInput","attendanceMissingProfileNeverCreates",
          "unsecuredDevice","continuousTime","scopedRequest","backupExclusion","appIdentity"}
found=set()
def scan(node):
    name=node.get("name","").rsplit("/",1)[-1].split("(")[0]
    assert name!="continuityWitness", "Unscoped capability test unexpectedly included"
    if name in expected and (node.get("result") or "").lower()=="passed":
        found.add(name)
    for child in node.get("children",[]): scan(child)
for node in json.load(sys.stdin)["testNodes"]: scan(node)
assert found==expected, "Missing exact required simulator cases: "+str(sorted(expected-found))
print("Actual simulator passed required cases:",len(found))
'
xcrun simctl uninstall "$device" de.craftos.craftosMobile >/dev/null
echo 'Disposable simulator denied unavailable SecureEnclave; no positive Keychain continuity or physical signature claimed'
