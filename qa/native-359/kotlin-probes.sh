#!/usr/bin/env bash
# Execute both exact Kotlin probes with the actual product Gradle compiler
# outputs and pinned Flutter Android embedding, not a local fake codec.
set -euo pipefail
test "$GITHUB_ACTIONS" = true
test "$HOSTED" = github-hosted
test "$GITHUB_REF" = refs/heads/test/p06-03-native-attendance
test -n "$GRADLE_USER_HOME"
test "$(git -C "$RUNNER_TEMP/sdk/flutter" rev-parse HEAD)" = "$SDK_REV"
engine=$(tr -d '\r\n' < "$RUNNER_TEMP/sdk/flutter/bin/internal/engine.version")
[[ $engine == 95122026668d749d712dbdb069255e7385e5029f ]]
bash android/gradlew -p android --no-daemon :app:compileDebugUnitTestKotlin
package=de/craftos/craftos_mobile
one_file() {
  local where=$1 pattern=$2
  local -a matches
  mapfile -t matches < <(find "$where" -type f -path "$pattern")
  [[ ${#matches[@]} == 1 ]] || { echo 'Expected one exact compiled QA artifact'; return 1; }
  printf '%s\n' "${matches[0]}"
}
main=$(one_file build/app "*/$package/OfflineAttendanceRequest.class")
test=$(one_file build/app "*/$package/OfflineAttendanceRequestProbeKt.class")
codec=$(one_file build/app "*/$package/OfflineAttendanceCodecProbe.class")
main="${main%/$package/*}"
test="${test%/$package/*}"
[[ "${codec%/$package/*}" == "$test" ]]
modules="$GRADLE_USER_HOME/caches/modules-2/files-2.1"
stdlib=$(one_file "$modules/org.jetbrains.kotlin/kotlin-stdlib/2.4.20" '*/kotlin-stdlib-2.4.20.jar')
flutter=$(one_file "$modules/io.flutter/flutter_embedding_debug/1.0.0-$engine" '*/flutter_embedding_debug-*.jar')
jar tf "$flutter" | grep -Fx 'io/flutter/plugin/common/StandardMessageCodec.class' >/dev/null
cp="$main:$test:$stdlib:$flutter"
java -cp "$cp" de.craftos.craftos_mobile.OfflineAttendanceRequestProbeKt
java -cp "$cp" de.craftos.craftos_mobile.OfflineAttendanceCodecProbe
