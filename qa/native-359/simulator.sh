#!/usr/bin/env bash
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
test "$GITHUB_REPOSITORY" = rygos/CraftOS
test "$GITHUB_REF" = refs/heads/test/p06-03-native-attendance
test "$(uname -m)" = x86_64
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
xcrun simctl boot "$device"
xcrun simctl bootstatus "$device" -b > "$RUNNER_TEMP/qa359-ios-boot.txt"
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
if ! xcodebuild test -workspace ios/Runner.xcworkspace -scheme Runner -configuration Debug \
    -destination "platform=iOS Simulator,id=$device" -parallel-testing-enabled NO \
    CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO "${selectors[@]}" \
    -resultBundlePath "$xc" > "$out" 2>&1; then
  grep -E ' error:|Test run with|failed after|TEST FAILED|Testing failed|No such module' "$out" | sed -E 's|/Users/[^ ]*|<file>|g' | cut -c1-180 | tail -15 || true
  exit 1
fi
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
