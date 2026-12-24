# P06-03: already-bound same-session activation core

This is an unregistered preparatory core, not a product enrollment or
navigation path. The current directory remains read-only. Explicit activation
accepts one exact current opaque own-device row and finds only the existing
queue already registered in that same personal session. It additionally
requires the gate's exact current owner and a privately minted one-shot
activation choice. No queue is created or published by this entry; an
ordinary fresh login or unbound profile is refused before native access.

After the previously tested read-only provenance, native continuity/clock
and fresh same-page server-head verification, one writer transaction checks
the exact same metadata again. Only the exact existing grant table definition
(shared with its creator), ordinary STRICT metadata schema, no extra indexes,
triggers or outbound FKs and no unknown journal sidecars are allowed. The
writer takes BEGIN IMMEDIATE with zero busy timeout, then samples continuity
and clocks again, checks for selection change, and commits only last_utc,
last_uptime and remaining. Both actual native clock elapsed time and the
fresh server receipt bound must allow positive time; the smaller remaining
budget is written. One affected row and exact expected post-update metadata
are required before a synchronous current-generation/cancellation guard
and COMMIT. Denial rolls back; there is no renewal or new authority.
The gate serializes operations in this isolate. The sidecar checks surround
opening and acquiring the writer transaction; they are not an OS-level
hostile-filesystem lock. No claim is made against an external malicious
process that can replace the app-private vault itself.

An exact freshly observed explicit server revocation, expired/re-authorization
state of the same device (higher nonbackward revision for revoked, exact
same-revision issuance/expiry or newer nonbackward recording for other denial
states, consistent with the server observation time) after local proof
uses the existing registered durable loss path. Only an exact already-bound
activation installs the existing active-key seal fallback; on a held writer,
rollback/close precedes the fallback seal and the key is not retained. The
pure read-only diagnostic does not install this callback. Actual 401/logout remains
handled by the existing session/gate mechanism. Missing/moved/ambiguous row,
stale selection, transport failure, or changed active head does not establish
revocation or access. No key creation, challenge/signature, enrollment,
fresh-login transfer, index, new server permission or unbound publication.

Synthetic TLS/SQLCipher fixture cases check nonextending successful
activation and subsequent exact typed attendance readback, preserved original
pending operation/marker and binding, held final native clock + selection
change, duplicate operation rejection, trigger/index lookalikes, competing
writer and deliberate retry, rollback clock, fresh login no native opening,
inconsistent denied-head negatives, exact revoked registered loss and held
writer logout rollback/seal. Real devices, customer data, 72-hour test
and normal product navigation/CI are not claimed.
