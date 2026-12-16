#!/usr/bin/env bash
# Container-only helper. Reserve stdout for the transaction log.
set -euo pipefail
products=$1 orders=$2 companies=$3 clients=$4 tps=$5 warmup=$6 duration=$7
export PGHOST="$PWD/socket" PGPORT=5432 PGUSER=postgres PGDATABASE=postgres
unset PGSERVICE PGSERVICEFILE PGHOSTADDR
mkdir "$PGHOST"
initdb -D data --locale=C --encoding=UTF8 --auth-local=peer --auth-host=scram-sha-256 >init.log
pg_ctl -D data -l postgres.log -o "-c listen_addresses= -k $PGHOST -c max_connections=270" -w start >&2
trap 'pg_ctl -D data -m fast -w stop >&2' EXIT
psql=(psql -X -w -v ON_ERROR_STOP=1)
[[ $("${psql[@]}" -Atc 'SHOW server_version_num') == 180007 ]]
"${psql[@]}" -v products="$products" -v orders="$orders" -v companies="$companies" -f seed.sql >&2
bench=(pgbench -n --exit-on-abort -M prepared -c "$clients" -R "$tps"
       -D "products=$products" -D "orders=$orders" -D "companies=$companies"
       -f detail.sql@7 -f search.sql@3)
"${bench[@]}" --random-seed=16 -T "$warmup" >&2
"${bench[@]}" --random-seed=17 -T "$duration" -l --log-prefix=measurement >&2
cat measurement.*
