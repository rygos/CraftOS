#!/usr/bin/env bash
set -euo pipefail

engine=${1:-podman}
case "$engine" in
  podman|docker) ;;
  *) printf 'Aufruf: bash run.sh [podman|docker]\n' >&2; exit 2 ;;
esac
probe_dir=$(cd -- "$(dirname -- "$0")" && pwd)
image='docker.io/library/postgres@sha256:e742a2668255221388004f3a42b6150a2103f5054ab3a4a93ae9e4f01e551c35'

# No host mount, port, user profile, existing database or application secrets.
# Only checked-in probe inputs are copied. PostgreSQL uses a private Unix socket.
tar -C "$probe_dir" -cf - 001_roles.sql 002_organization.sql verify.sql failing_migration.sql |
  "$engine" run --rm --interactive --pull=missing --network=none --read-only \
    --cap-drop=ALL --security-opt=no-new-privileges \
    --tmpfs /var/lib/postgresql:ro,noexec,nosuid,nodev,size=1m \
    --tmpfs /tmp:rw,noexec,nosuid,nodev,size=192m,mode=1777 --user postgres \
    --env LC_ALL=C --entrypoint /bin/bash "$image" -ceu '
      umask 077
      work=$(mktemp -d /tmp/craftos-db.XXXXXXXX)
      mkdir "$work/probe" "$work/socket"
      tar -xf - -C "$work/probe"
      export PGHOST="$work/socket" PGPORT=5432 PGUSER=postgres PGDATABASE=postgres
      unset PGSERVICE PGSERVICEFILE PGHOSTADDR
      initdb -D "$work/data" -U postgres --locale=C --encoding=UTF8 --auth-local=peer --auth-host=scram-sha-256 > "$work/init.log" || { cat "$work/init.log" >&2; exit 1; }
      pg_ctl -D "$work/data" -l "$work/postgres.log" -o "-c listen_addresses= -k $work/socket" -w start || { cat "$work/postgres.log" >&2; exit 1; }
      trap '\''pg_ctl -D "$work/data" -m fast -w stop >/dev/null'\'' EXIT
      psql -X -w -v ON_ERROR_STOP=1 -Atc "SELECT version()"
      test "$(psql -X -w -v ON_ERROR_STOP=1 -Atc "SHOW server_version_num")" = 180007
      for migration in 001_roles.sql 002_organization.sql; do
        psql -X -w -v ON_ERROR_STOP=1 --single-transaction -qf "$work/probe/$migration"
      done
      psql -X -w -v ON_ERROR_STOP=1 -qf "$work/probe/verify.sql"
      status=0
      psql -X -w -v ON_ERROR_STOP=1 -v VERBOSITY=verbose --single-transaction -qf "$work/probe/failing_migration.sql" > "$work/rollback.log" 2>&1 || status=$?
      # Match the diagnostic header, not echoed SQL or CONTEXT text.
      if [ "$status" -ne 3 ] || ! grep -Eq "^psql:[^[:space:]]+/failing_migration[.]sql:[0-9]+: ERROR: +C0005: P0005 expected DDL rollback$" "$work/rollback.log"; then
        printf "Unerwartetes Ergebnis der Rollback-Probe (psql-Exitcode: %s).\n" "$status" >&2
        cat "$work/rollback.log" >&2; exit 1
      fi
      test "$(psql -X -w -v ON_ERROR_STOP=1 -Atc '\''SELECT pg_catalog.to_regclass($$craftos_probe_org.must_roll_back$$) IS NULL'\'')" = t
      printf "ok - failing transactional migration left no relation\n"
    '
