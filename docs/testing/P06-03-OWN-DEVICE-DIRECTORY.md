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

The directory displays a read-only server observation. Its rows establish
neither the presence of a local key and continuity witness nor access to
an encrypted vault. There is no native call, signing, key creation,
registration, renewal, queue opening, local profile index or navigation
to the attendance page.

## Personal app walkthrough

Run the [P06-02 MainApp walkthrough](P06-02-MOBILE-ANSICHT.md)
with `--walkthrough` against this combined source. It adds a mandatory
directory step to the 34 checks for the exact visit on #425, bringing the total to 35.
The normal personal HTTPS smoke run without this option still requires
17 checks. The synthetic installer has the same existing personal order
permissions as the original test.

After the second visit has been withdrawn and the first one reopened, tap
“Eigene Geräteprofile”. The visit time, customer and site disappear immediately. The
server observation is loaded only after “Geräteprofile laden”. For this
fresh synthetic account, the actual host returns an empty directory.
“Eigene Aufträge” loads a new list. The old detail and directory state
remain hidden. Before logout, the driver checks that the same personal
login remains active and that the private PostgreSQL database still has
no offline revisions, mobile attendance receipts or conflict claims.
A second MainApp test uses a local TLS fixture with nonempty pages.
It freezes the first response before holding it across navigation back
to orders. Reopening the screen starts no read. A second explicit load
returns a different device. Only then is the first response released.
After the server finishes or observes cancellation, only the second
device may be visible. The user selects it and changes the tenant selection.
The test checks the complete personal path sequence through that change,
including the precise label path and two directory GETs without a query.
This also detects unexpected calls that would leave no database receipt.
Only system readiness is injected in this fixture. The Kestrel run checks
actual readiness. Neither test requires a physical device profile.

## Remaining integration gates

The [local inspection](P06-03-LOCAL-DEVICE-INSPECTION.md) and
[bound activation](P06-03-BOUND-DEVICE-ACTIVATION.md) APIs remain
separate from the directory. Bound activation requires the exact queue
already owned by this same login. The [first-use intent](P06-01-ENROLLMENT-INTENT.md)
only prepares a candidate in memory. A fresh login never recovers old
session authority through directory selection. The separate
[first-use test protocol](P06-03-ERSTREGISTRIERUNG.md) exercises cancellation,
uncertain receipts and preservation of unsent work with a synthetic
device peer. The directory never calls it. Native durable provenance,
renewal, local discovery
after restart, physical devices and the three-day offline run require
separate evidence. The SDK gate for #338 and the integration gate #420
remain in effect.
