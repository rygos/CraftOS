#!/usr/bin/env bash
# The outer process sends only the two scripts to a new container. No host data mounts.
set -euo pipefail
if [[ ${1:-} != --isolated ]]; then
    cd -- "$(dirname -- "$0")/../.."
    image=$(awk '/image: docker.io\/library\/postgres/ { print $2 }' infrastructure/docker/compose.dev.yaml)
    [[ "$image" =~ ^docker.io/library/postgres@sha256:[a-f0-9]{64}$ ]]
    tar -cf - infrastructure/backup/recover-point.sh tests/integration/pitr_smoke.sh |
        podman --remote=false run --rm --network none --user postgres --entrypoint bash \
            --tmpfs /tmp:rw,noexec,nosuid,nodev,size=512M,mode=1777 -i "$image" -ec \
            'cd /tmp && tar -xf - && bash tests/integration/pitr_smoke.sh --isolated'
    exit
fi
umask 077
[[ "$(id -un)" == postgres && "$(ls /sys/class/net)" == lo ]]
work=$(mktemp -d)
cd "$work"
anchor=51e4454c-a8ea-4fa2-a42d-619dddb07c3f
other=94c7f085-55cb-4e16-ad3b-dcba83f73d01
mkdir wal empty
export PGHOST="$work" PGUSER=postgres PGDATABASE=craftos
initdb --auth-local=peer --auth-host=reject --locale=C --encoding=UTF8 -D data > init.log
cat >> data/postgresql.conf <<EOF
listen_addresses = ''
unix_socket_directories = '$work'
archive_mode = on
archive_command = 'test ! -f $work/wal/%f && cp %p $work/wal/%f'
EOF
pg_ctl -D data -l primary.log -w start
createdb craftos
db() { psql -X -Atqw -v ON_ERROR_STOP=1 -c "$1"; }
db "CREATE SCHEMA tenancy; CREATE TABLE tenancy.tenant(id uuid PRIMARY KEY, name text NOT NULL);
    INSERT INTO tenancy.tenant VALUES ('$anchor','original');
    CREATE SCHEMA craftos_host; CREATE TABLE craftos_host.capability(key text PRIMARY KEY, version int);
    INSERT INTO craftos_host.capability VALUES ('foundation',1);"
pg_basebackup -D base -Fp -X stream -c fast --manifest-checksums=SHA256
db "UPDATE tenancy.tenant SET name='vorher' WHERE id='$anchor'"
cutoff=$(db "SELECT to_char(clock_timestamp() AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS.US') || '+00'")
db "UPDATE tenancy.tenant SET name='nachher' WHERE id='$anchor'"
db 'SELECT pg_switch_wal()' >/dev/null
pg_ctl -D data -m fast -w stop

run_recovery() { bash /tmp/infrastructure/backup/recover-point.sh "$work/base" "$work/$1" "$cutoff" "$work/$2" "$3"; }
run_recovery wal stage "$anchor"
test -s stage/verified-point
export PGHOST="$work/stage"
pg_ctl -D stage/data -l review.log -w start
test "$(db "SELECT name FROM tenancy.tenant WHERE id='$anchor'")" = vorher
pg_ctl -D stage/data -m fast -w stop
echo 'ok - PostgreSQL replay retains the earlier commit and excludes the later commit'
if run_recovery wal stage "$anchor"; then exit 1; fi
if run_recovery empty gap "$anchor"; then exit 1; fi
test ! -e gap/verified-point
if run_recovery wal foreign "$other"; then exit 1; fi
test ! -e foreign/verified-point
printf 'damaged\n' >> base/pg_ident.conf
if run_recovery wal damaged "$anchor"; then exit 1; fi
test ! -e damaged/verified-point
echo 'ok - existing target, missing WAL, wrong anchor and damaged base cannot pass'
