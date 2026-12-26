# P06: personal online device directory (#359)

The personal workspace now offers **Eigene Geräteprofile**, after personal
HTTPS login and explicit tenant/company selection. The user must deliberately
load each page, and can select one displayed profile by its exact identifier.
The existing own-device endpoint has no display name or current-device flag.
Only an identifier, server-observed state and expiry appear, with the validated
server observation timestamp and explicit UTC labels. Every state describes
what was reported on load, not a continuously verified current state; the returned account and
membership are pinned internally and are not displayed. Pages are limited to
25 ascending identifiers with the exact returned cursor and same server scope.
Cancellation, selection generation change or logout invalidate the observation.

The selected device is marked immediately below its own row. “Auswahl
aufheben” clears only that mark, with no network or native call. A
refresh or page change clears the mark before dispatch and invalidates
all previously rendered controls. An earlier row index cannot select a
new device while a read is pending. A replaced login detaches the old
listener and discards its page, even when both server replies would have
identical IDs. The new owner must explicitly load its own directory.
A stale continuation button cannot forward a newer page's cursor.

The dedicated Flutter TLS widget tests exercise a delayed refresh,
replacement login and selection loss, two full pages with different
cursors, keyboard clearing and a fail-on-use native channel. A user
can inspect one online observation and return to orders without
registering, opening, activating or renewing any local device.

This is a read-only server observation, not a local device selection grant.
There is no native call, signing, key creation, registration, renewal, queue
opening or profile index. A server-active row is not evidence that its local
native key, continuity witness, encrypted database or issuing session exist.
Clicking one row never opens the attendance page.

Next acceptance gate: before enabling an existing-device local recheck,
prove the exact local key and previously committed issuing session using the
existing native/storage contracts, without a new key, rotation or enrollment.
The current recheck can perform conservative seal/legacy-upgrade work before
its final receipt check and registers an online queue while checking the
server. A navigation cancellation must not permit stale registration or
unintended local mutation. A separately reviewed, generation-bound local
proof/recheck is needed before routing to the typed attendance screen.
Fresh login renewal, persistent discovery, first enrollment, real device and
three-day offline acceptance are not implied.

Synthetic TLS fixture tests cover exact scope, account drift across pages,
session mismatch, cursor duplicates, bounds, stale in-flight generation, observed 401 invalidation and
read-only explicit widget selection. No SQLCipher/physical-device proof is
claimed for this directory-only slice.
