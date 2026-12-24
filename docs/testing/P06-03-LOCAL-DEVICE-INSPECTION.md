# P06-03: read-only local device inspection preparation

This unregistered diagnostic accepts one opaque current own-device directory
page and selected row, same personal session and generation only. It never
binds a queue, exposes a raw profile or key, grants access, activates the
attendance screen, creates/renews an authorization, signs, or enrolls.
Nothing is invoked by viewing or clicking the directory's existing rows.

The diagnostic invokes existing native access with create:false and no
challenge, then opens the existing SQLCipher database in read-only mode.
It refuses nonregular files, journal sidecars and unexpected metadata schema,
and rejects views, virtual/shadow, non-STRICT lookalike metadata objects,
extra generated/hidden columns
before reading rows. It queries only the exact existing binding and clock metadata. It rejects
a different origin/issuer, invalid witness, pending renewal intent, or
expired/invalid local clock budget. The exact same directory page is freshly
read using its original cursor and pinned personal server scope. The
fresh server observation cannot be older than the original. The
selected active head must still match the locally committed revision, issue
and expiry. Native continuity and clocks are sampled before and after the
request and the read-only local metadata snapshot must remain unchanged.
A positive result is a momentary diagnostic observation, not an authorization
or proof of real physical-device operation. No budget is advanced or persisted.

The ordinary gate's in-memory attendance-view invalidation on entry and
already-bound session 401/logout loss handling are unchanged. An existing
prebound gate may therefore seal as required by those existing loss paths;
the diagnostic itself never writes data, and negative cases involving such
actual known loss are not promised byte-identical. Missing, stale, canceled, ambiguous or revoked inspection all
return false; this diagnostic does not establish a new gate or claim to
complete mandatory durable loss handling for an unbound profile. Final
activation/recheck and exact authoritative loss sealing remain separate
reviewed work. No mutation/upgrade/repair of the SQLCipher database occurs.
The existing iOS vault access reapplies file protection and backup-exclusion
attributes, so this is not a claim of zero native filesystem metadata changes.

Tests use the existing actual TLS/SQLCipher fixture and synthetic mocked
native clock/key/witness. They compare database bytes, original pending row
and marker, exact no-create/no-challenge native arguments, no POST/sign/rotate,
held-key selection cancellation, duplicate shared in-flight cancellation (including order GET collision),
view/virtual metadata lookalikes, backwards server observation and changed
server/local issuing session.
No physical-device, actual iOS Keychain, Android Keystore or 72-hour test
is represented.
