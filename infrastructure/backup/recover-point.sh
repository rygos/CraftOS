#!/usr/bin/env bash
# PostgreSQL 18, one trusted primary timeline. Operate on a new, offline copy only.
set -euo pipefail
umask 077
export LC_ALL=C
unset PGOPTIONS PGSERVICE PGSERVICEFILE PGHOSTADDR PGPASSWORD PGPORT PGDATABASE
base=${1:?missing plain base backup}
wal=${2:?missing WAL archive}
point=${3:?missing UTC timestamp}
target=${4:?missing private destination}
anchor=${5:?missing tenant UUID}

[[ "$(id -un)" == postgres && "$(ls /sys/class/net)" == lo ]]
[[ "$point" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}\ [0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{6}\+00$ ]]
[[ "$anchor" =~ ^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$ ]]
for directory in "$base" "$wal" "$target"; do
    [[ "$directory" =~ ^/[A-Za-z0-9_.\/-]+$ && "$directory" == "$(realpath -m -- "$directory")" ]]
done
for directory in "$base" "$wal"; do
    [[ -d "$directory" && "$target/" != "$directory/"* ]]
    [[ -z "$(find "$directory" ! -type d ! -type f -print -quit)" ]]
done
[[ "$(< "$base/PG_VERSION")" == 18 && ! -e "$base/standby.signal" && ! -e "$base/recovery.signal" ]]
mkdir -m 0700 -- "$target"
data="$target/data"
cp -R -- "$base" "$data"
chmod 0700 "$data"
pg_verifybackup "$data" > "$target/verify.log" 2>&1

# Do not inherit external preload, standby, archive or connection settings from the source.
: > "$data/postgresql.auto.conf"
printf '%s\n' 'local all postgres peer' > "$data/pg_hba.conf"
: > "$data/pg_ident.conf"
cat > "$data/postgresql.conf" <<EOF
listen_addresses = ''
unix_socket_directories = '$target'
hot_standby = off
archive_mode = off
restore_command = 'cp $wal/%f %p'
recovery_target_timeline = 'current'
recovery_target_time = '$point'
recovery_target_inclusive = on
recovery_target_action = 'promote'
EOF
touch "$data/recovery.signal"
shutdown_copy() {
    if [[ -s "$data/postmaster.pid" ]]; then
        pg_ctl -D "$data" -w -m fast stop
    fi
}
trap shutdown_copy EXIT
deadline=$((SECONDS + 120))
pg_ctl -D "$data" -w -t 120 -l "$target/recovery.log" start
until [[ ! -e "$data/recovery.signal" ]] && pg_isready -q -h "$target" -U postgres -d craftos -t 1; do
    if (( SECONDS >= deadline )) || ! pg_ctl -D "$data" status >/dev/null; then
        printf '%s\n' 'Recovery did not finish. Inspect recovery.log in the isolated destination.' >&2
        exit 1
    fi
    sleep 0.1
done
result=$(psql -X -qwAt -h "$target" -U postgres -d craftos -v ON_ERROR_STOP=1 -c "
    SELECT NOT pg_is_in_recovery() AND pg_last_xact_replay_timestamp() <= '$point'::timestamptz
      AND EXISTS (SELECT FROM craftos_host.capability WHERE key='foundation' AND version=1)
      AND EXISTS (SELECT FROM tenancy.tenant WHERE id='$anchor'::uuid);")
[[ "$result" == t ]]
shutdown_copy
trap - EXIT
pg_controldata "$data" | grep -Eq '^Database cluster state: +shut down$'
printf '%s\n' "$point" > "$target/verified-point"
