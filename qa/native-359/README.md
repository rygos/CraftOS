# Native attendance proof QA only

Product: `f4566b8032884a357eab2ca31b65c1dbe628721b` / tree
`37d4ecbc42a410e92f4c53f9c3935bf30d19a03c` (Draft #406 / #359).
This branch contains only the isolated hosted runner harness. No product file
is modified; its QA target is copied into the disposable checkout only.
Do not start before exact normal Flutter green and independent source review.

Android: standard public ubuntu-24.04 hosted runner, existing prior harness
lifecycle with exact pre-pinned SDK runtime subset from product sdk.lock and
vendor metadata, no new SDK license acceptance. The actual build uses the
exact Flutter commit, its pinned Gradle wrapper and product Kotlin plugin.
The pure parser and actual Flutter Java StandardMessageCodec probes run
from actual compiled Gradle classes. One fresh API34 x86_64 KVM emulator
gets a synthetic temporary PIN. Only its verified system credential dialog
receives that PIN, never passed in host argv/logs. The QA app has a deliberately
synthetic native-only enrollment/profile, no server or production authority.

- Native proof phase 2: ordinary existing enrollment method, independent
  DER enrollment proof verification, synthetic encrypted profile and
  pending sample. The wrapped key and original DB are checked by hashes;
  independent stock SQLite must fail with SQLITE_NOTADB.
- Phase 3: new app process, actual credential prompt, exact own-attendance
  fixed-domain DER independently validated and public key matches enrollment.
- Phase 4: scalar/bool/float/wrong typed list, empty or zero budget,
  malformed digest/extra field, wrong profile, wrong witness, wrong boot and
  already expired clock all deny without an approved prompt.
- Phase 5: actual credential prompt canceled.
- Phase 6: actual credential prompt held until native time budget elapsed;
  actual confirmation still denies.
- Phase 7: actual credential prompt held while separate existing continuity
  path invalidates the witness, verified missing before confirmation, denies.
- Phase 8: explicit synthetic QA witness recreation, same existing key and
  exact DER proof, no key replacement. This is not actual server reauthorization.

Every phase starts and stops its own app process; real proof files exist only
for expected positive phases, no key/raw response/witness logged. Encrypted
original and wrapped-key hashes unchanged. The driver owns only this AVD,
verifies its name and emulator identity, removes its QA app, terminates its
process, and restores temporary runner KVM ACL. No physical device claim.

iOS: prior public standard macos-15-intel hosted runner, exact Flutter and
source; actual simulator build with no signing and fresh owned iPhone
simulator. RunnerTests result bundle must record the ten specifically
selected new parser/codec/unavailable-key and unchanged pure baseline
cases as passed. The separate positive `continuityWitness` is unchanged
in product and is **not part of this targeted run or accepted**:
[prior actual Intel hosted failure](https://github.com/rygos/CraftOS/actions/runs/51314658498/job/158522398261)
returned `DeviceError.unavailable` (precise cause not established there);
[separate actual ARM64 diagnostic](https://github.com/rygos/CraftOS/actions/runs/51326474560)
observed missing entitlement and negative platform capability, no positive
witness proof. This targeted run does not repeat that known unsupported
positive capability or change normal CI; physical signed-device continuity
and positive SecureEnclave proof remain open. The simulator is deleted
afterward. No physical device/boot/72h claim.

Separate from the real SQLCipher/TLS protected Dart flow tested in ordinary
CI. Test-only MethodChannel calls here exercise the native boundary;
they are not an app UI entrypoint or bypass in product. No real data,
credentials, identity, network login or external recipient. No artifacts
containing credentials or key material are published.

Actual prior exact-product run [51451034766](https://github.com/rygos/CraftOS/actions/runs/51451034766):
Android passed; iOS built and booted but its outer 10-minute step timed out
before any test verdicts (7m07s left for xcodebuild; prior Intel test
invocation alone took 7m42s). This separate iOS-only branch runs the same
ten selectors with a 20-minute step and 45-minute job, phase timestamps,
and fixed sanitized status diagnostics. Android is not rerun and its
existing result remains separate. No positive iOS test or physical
device result is claimed yet; one bounded follow-up only.
