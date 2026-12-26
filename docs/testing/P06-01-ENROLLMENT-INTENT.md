# P06: explicit first-use enrollment preparation

The personal session can prepare one private in-memory first-use intention
from its own current server-returned first directory page (including an
empty page). This is only an unregistered preparatory contract, not product
navigation, native provisioning, registration, a grant or a signed request.
It generates one candidate UUIDv4 and one request UUIDv4 once with the secure
random generator, pins the exact server scope/current personal owner and
selection generation, and never generates a replacement for that login.
A stale or canceled intention hides its candidate identifier. No key, account,
membership, request ID or credential is exposed by the preparation.
There is no UI caller. The separate [one-use confirmation protocol](P06-03-ERSTREGISTRIERUNG.md)
requires the latest, empty first page and affirmative local provenance.
Only its synthetic test peer can proceed past the anonymous capability
check. It never authorizes a queue.

Confirmation distinguishes a merely prepared or canceled intent from
an **unconfirmed** enrollment after a possible side effect. Never retry
or replace the latter automatically. In the existing
authorization implementation, provisional queue ownership is published
before proof/receipt and continuity is rotated before the native create
prompt. A late cancellation can leave native key/witness or an uncertain
server receipt. Native existing-key/open semantics cannot reconstruct
missing SQLCipher data, and existing replay requires committed local
binding. Preserve any orphan vault and unsent data. An explicit support/
revocation and deliberate replacement workflow is required, not silent
key reissue or repeated new UUID generation. The execution core must carry
the originating selection/cancellation through every side effect/native
callback/fixed-domain POST/commit and distinguish a provisional loss
registration from ready queue ownership.

For renewal, explicitly select the exact server device row online, then
prove the existing native key and local identity/old issuer before invoking
the already approved fresh-login protocol. The existing renewal deliberately
rotates continuity and seals the old grant before fresh credentials; make
that consequence clear and preserve encrypted pending work even on failure.
A missing local key or vault is not a request for replacement. No new
enrollment/renewal/native behavior, persistent index, rights, broad
directory access, or key export is added here.

After app restart an online user can reselect the exact device UUID from
the existing personal directory. A full offline process restart cannot
derive the five profile IDs from the local hashed vault path; a minimal
device-private nonbackup locator for normal profile access remains separate
from the narrowly scoped, locked first-use reservation tested here.
The iOS native clock deliberately uses a process marker and cannot yet prove
same-boot continuity across process restarts. Android same-boot process
restart and genuine three-day acceptance require actual device tests.

The preparation-only TLS fixture tests cover first-page/empty scope, explicit stable
candidate, canceled request, duplicate preparation, foreign owner,
continuation page, same-company reselection and nonreplacement. No native
access, POST, key creation, route, or grant is executed by these tests.
