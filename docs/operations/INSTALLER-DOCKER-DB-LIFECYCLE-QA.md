# Installer: isolated Docker DB-only lifecycle QA (#411)

This is **synthetic QA**, not an installer or customer configuration. The previously
isolated rootless-Podman lifecycle (run 51672012824) is independent; it is not
repeated here. Prior Docker run 51675173056 reached genuine audited OCI and Docker archive derivative generation, then exited before any confirmed lifecycle evidence. Its bounded reporter suppressed an unlisted/unknown failure. This diagnostic sibling keeps every original guard, adds a fixed compile/import check before build, unbuffered phase markers, and fixed boolean archive/identity observations only. It has not executed the corrected diagnostic yet.

The diagnostic-only dedicated workflow branch `test/installer-docker-db-lifecycle-411-diagnostic` requires
the exact successful Podman QA checkpoint as parent and exactly three additive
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
