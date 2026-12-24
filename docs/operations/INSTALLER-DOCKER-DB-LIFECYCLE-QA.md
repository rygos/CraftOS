# Installer: isolated Docker DB-only lifecycle QA (#411)

This is **synthetic QA**, not an installer or customer configuration. The previously
isolated rootless-Podman lifecycle (run 51672012824) is independent; it is not
repeated here. Prior actual Docker attempts 51675173056 and 51676464367 reached genuine audited OCI and Docker archive production, but not Docker load or lifecycle. The second isolated diagnostic established a valid producer digest and bounded unique canonical member name, but a disallowed member type. Actual run 51678319577 then passed all 30 fixtures, genuine OCI verification, exact link-free projection and exact loaded backend identity on the local non-rootless Docker daemon. It stopped before the DB lifecycle at the pinned PostgreSQL RepoDigest check. The new QA checkpoint accepts only the exact additional official familiar name `postgres@` with the unchanged independently pinned digest and requires Linux/amd64. Moby v28.0.4 [image inspect](https://github.com/moby/moby/blob/v28.0.4/daemon/images/image_inspect.go) uses the familiar repository spelling, which omits `docker.io/library/` for the official image. [Pinned manifest pull](https://github.com/moby/moby/blob/v28.0.4/distribution/pull_v2.go) preserves the requested digest even when selecting the platform manifest. No platform digest substitution or unknown name is accepted; the exact observed config ID and PostgreSQL18.7 boundary are unchanged. This corrected checkpoint has not run its genuine Docker lifecycle yet.

The dedicated workflow branch `test/installer-docker-db-lifecycle-411-pg-digest` requires
the exact successful Podman QA checkpoint as parent and exactly five additive
QA files. It builds the genuine current backend with the unchanged locked
Release/OCI recipe and existing strict audits/Trivy gate using rootless Podman.
The unchanged recipe's own network-none ID and startup-refusal checks remain
part of the build, not a second Podman lifecycle. An independently observed
same-run SHA pins the Docker archive derivative. Original OCI config digest,
derivative config bytes, exact candidate tag, platform, revision and Docker
loaded image config/rootfs identity must agree. This is same-run integrity,
**not** signed release provenance or independently published authenticity.

The harness requires an existing supported local **non-rootless** Docker daemon
accessed as the ordinary non-root runner, no userns remap, no daemon setup, no
sudo, no global CA, no new privileges or host database port. It pins the
local socket and daemon ID observationally (not atomically). Any unsupported
copy-up/UID, network, TLS or artifact behavior fails the test. The pinned
public PG18 development image is for synthetic QA only; BL-004 remains.

## Strict link-free Docker load projection

Podman 4.9.3 vendors containers/image v5.29.2. Its [archive writer](https://github.com/podman-container-tools/podman/blob/v4.9.3/vendor/github.com/containers/image/v5/docker/internal/tarfile/writer.go)
emits modern regular root config/layer members plus deterministic legacy
per-layer metadata including a leaf symlink. The [archive destination](https://github.com/podman-container-tools/podman/blob/v4.9.3/vendor/github.com/containers/image/v5/docker/internal/tarfile/dest.go)
requires decompressed layers, so each exact physical layer is bound to the
ordered original config diff_id using a streaming SHA-256. Moby's
[v28.0.4 modern archive loader](https://github.com/moby/moby/blob/v28.0.4/image/tarexport/load.go)
uses the modern manifest's config, ordered layers and tag, not the legacy
repository path when the modern manifest is present.

The CI-only parser is deliberately limited to this exact Podman version and
same-run owned producer. It physically scans bounded USTAR headers, validates
complete padding/terminator, rejects PAX/GNU/extensions/hardlinks/special
members/duplicate names and noncanonical aliases, and admits only the fixed
legacy leaf link shape for validation as inert bytes. It neither follows nor
extracts links. Every allowed legacy link must map uniquely to the ordered
regular physical layers; VERSION, legacy JSON id/parent chain and top metadata,
sole exact repository tag and exact complete member set must agree. JSON
duplicate keys are rejected, and original config digest/platform/revision and
all physical uncompressed diff_ids must match.

Only after complete validation, a distinct exclusive private regular USTAR
is generated with the unchanged modern manifest, original config bytes and
ordered regular physical layer bytes. No legacy metadata or links are
copied. The exact output member set, byte identities, original config,
diff_ids, archive SHA and fixed file identity are verified again. The original
strict no-links verifier also checks the projection. Docker receives only an
already opened verified regular projection stream; the original link-bearing
producer is never loaded. Input/output digests are rechecked after load.
Unknown layout fails closed, no fallback.

Actual local synthetic fixtures: 30/30, no skips (canonical projection plus
negative link/path/hash/JSON/tag/metadata/duplicate/PAX/trailer, and existing
output/input-link safety). The workflow repeats all 30 before expensive
builds. These fixtures are not real Docker or release-authenticity evidence.

## Run-owned synthetic state

Each source and restore instance has an independent random UUID label,
new internal IPv4 bridge, exact tracked container IDs, and new local named
volumes. A stopped create-only image seeder requests normal Docker copy-up
from the fixed existing image-owned directory. A separate pinned PG image
helper with the actual non-root numeric owner verifies the empty volume and
exact initial owner/mode, then seals **only that volume root** to 0700. It
does not run as root, chown, change host files, use added capabilities or
modify daemon settings. It consumes fixed-name private secret data solely
via stdin; each file must be regular, nonlinked, owner-only 0600. No values
are placed in Docker config environment, arguments, image layers or logs.
The stock PG entrypoint reads its initial password from the scoped file in
its own ephemeral process, not Docker config. All subsequent mounts use
volume-nocopy; per-role volumes are read-only to services.

| Run-owned volume | Sole service use |
|---|---|
| PG data | persistent PG18 data only |
| PG secrets | PostgreSQL server TLS cert/key + HBA |
| PG init | initial PostgreSQL password file; absent after recreation |
| Host secrets | runtime connection, PG CA, Host HTTPS cert/key |
| Host identity keys | separate persistent writable keyring |
| Migrator secrets | migration connection + PG CA |
| Wrong CA | migration connection + deliberately wrong CA |

No arbitrary binds, anonymous volumes, shared daemon sockets or host network
are permitted. PG helper image's declared data mount is overridden by a fixed
tmpfs when appropriate. The actual container inspect and scoped non-root
namespace route probe must show one internal network without default IPv4
route, no IPv6-enabled bridge, no database published port and exactly one
Host port on 127.0.0.1. No external traffic is generated.

## Acceptance

1. Exact existing bootstrap role SQL into new empty synthetic PG18.7, no
   account/tenant/admin seed. Wrong CA must fail and leave the exact empty
   business catalog unchanged. Actual VerifyFull migration, repeat migration
   with equal fingerprints, direct HTTPS health/system readiness and SSL
   runtime connections.
2. Stop and recreate both PG and Host on their same run-owned persistent
   volumes, no attached initialization password on restart; compare row
   fingerprints and actual persisted identity keyring hashes.
3. Existing DB-only pg_dump under barrier, restore into entirely independent
   disposable target with existing bootstrap roles and RESTRICT on new empty
   schemas only; compare source/target fingerprints and HTTPS readiness.
4. Remove only observed exact run-owned containers, volumes, networks and
   candidate image; no force/prune. Pinned public base image remains in the
   disposable hosted runner's cache. Unknown identifiers fail closed. Private
   staging and diagnostic logs are removed; no raw output is uploaded.

Successful evidence requires every fixed marker and actual zero exit. This
does not establish rootless Docker, installed customer servers, production
trust or release signing, full encrypted backup/restore (tenant anchors,
keyring and S3), migration of customer data, platform bootstrap, externally
reachable HTTPS or IDS supplier integration. This per-role sealed-volume
strategy is a synthetic test mechanism, **not** a production mount-layout
decision or customer prerequisite. The customer host remains Docker/Podman
only; Python is internal CI tooling. No production activation and no
additional privileges or paid resource are authorized by this source.
