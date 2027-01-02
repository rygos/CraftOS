#!/usr/bin/env bash
# Isolated local demo from this checkout. All application tools run in containers.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"

fail() { printf 'CraftOS: %s\n' "$*" >&2; exit 1; }
usage() { echo 'Aufruf: ./test.sh [--routing] [--engine podman|docker]'; }
choice=auto
routing=false
if [[ ${1:-} == --routing ]]; then routing=true; shift; fi
if [[ $# == 1 && ( $1 == -h || $1 == --help ) ]]; then
    usage
    exit 0
elif [[ $# == 2 && $1 == --engine && ( $2 == podman || $2 == docker ) ]]; then
    choice=$2
elif (( $# )); then
    usage >&2
    exit 2
fi
[[ $OSTYPE == linux* && $EUID != 0 ]] || fail 'Bitte als normaler Linux-Benutzer starten.'
for tool in find tar mktemp awk; do command -v "$tool" >/dev/null || fail "$tool fehlt."; done

scratch=$(mktemp -d /tmp/craftos-lab.XXXXXXXXXX)
run="craftos-lab-${scratch##*.}"
run=${run,,}
pg="$run-pg"
app="$run-app"
router="$run-osrm"
label="org.craftos.lab=$run"
engine=()
cli() { "${engine[@]}" "$@"; }

cleanup() {
    local status=$? container owner
    trap - EXIT
    trap '' INT TERM HUP
    set +e
    if [[ -n ${started:-} ]]; then
        echo 'Testlabor aufräumen …'
        for container in "$app" "$router" "$pg"; do
            owner=$(cli inspect --format '{{index .Config.Labels "org.craftos.lab"}}' "$container" 2>/dev/null)
            if [[ $owner == "$run" ]]; then
                cli rm -fv "$container" >/dev/null || status=1
            fi
        done
        owner=$(cli network inspect --format '{{index .Labels "org.craftos.lab"}}' "$run" 2>/dev/null)
        if [[ $owner == "$run" ]]; then cli network rm "$run" >/dev/null || status=1; fi
    fi
    # mktemp created this private CLI profile for this invocation alone.
    rm -rf -- "${scratch:?}"
    exit "$status"
}
trap cleanup EXIT
trap 'exit 0' INT
trap 'exit 143' TERM HUP

printf '%s\n' 'CraftOS-Lab-Phase: engine'
# No remote engine, inherited registry credentials or Compose project.
profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/run/user/$EUID}"
         "DOCKER_CONFIG=$scratch/docker" "REGISTRY_AUTH_FILE=$scratch/auth.json")
mkdir "$scratch/docker"
printf '{}\n' > "$scratch/auth.json"
if [[ $choice != docker ]] && command -v podman >/dev/null; then
    engine=("${profile[@]}" podman --remote=false)
    if [[ $(cli info --format '{{.Host.Security.Rootless}}' 2>/dev/null) != true ]]; then engine=(); fi
fi
if (( ! ${#engine[@]} )) && [[ $choice != podman ]] && command -v docker >/dev/null; then
    for socket in "/run/user/$EUID/docker.sock" /var/run/docker.sock; do
        [[ -S $socket ]] || continue
        engine=("${profile[@]}" docker --host "unix://$socket")
        if [[ $(cli --version) == 'Docker version '* &&
              $(cli version --format '{{.Server.Version}}' 2>/dev/null) =~ ^([0-9]+)\.[0-9]+\.[0-9]+(\+.*)?$ &&
              ${BASH_REMATCH[1]} -ge 28 ]]; then break; fi
        engine=()
    done
fi
(( ${#engine[@]} )) || fail 'Rootless Podman oder lokales Docker ab Version 28 mit BuildKit erforderlich.'

# Only build inputs, never .env, normal dev state, caches or credentials.
sources() {
    printf '%s\0' global.json Directory.Build.props infrastructure/docker/{Lab.Containerfile,host-roles.sql} \
        tools/{test_lab,lab_warning_review,bootstrap_host_db,dev,dev_accounts}.py \
        tests/integration/{tenancy_smoke,goods_fixture,movement_fixture,staffing_fixture,schedule_fixture,resource_fixture}.py
    printf '%s\0' src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz
    find src apps/web \( -name bin -o -name obj -o -name node_modules -o -name dist -o -name '.*' \) -prune -o \
        -type f \( -name '*.cs' -o -name '*.csproj' -o -name packages.lock.json -o -name appsettings.json \
        -o -name '*.ts' -o -name '*.tsx' -o -name '*.css' -o -name '*.html' -o -name '*.svg' -o -name '*.txt' \
        -o -name '*.001' -o -name '*.xml' -o -name 'package*.json' -o -name tsconfig.json \) -print0
}
build=(build)
# Optional public trust chain for package downloads behind an HTTPS proxy.
if [[ -n ${CRAFTOS_LAB_CA:-} ]]; then
    [[ -f $CRAFTOS_LAB_CA ]] && ! grep -q 'PRIVATE KEY' "$CRAFTOS_LAB_CA" || fail 'Öffentliche CA-Datei prüfen.'
    build+=(--secret "id=lab_ca,src=$CRAFTOS_LAB_CA")
fi
for key in http_proxy https_proxy HTTP_PROXY HTTPS_PROXY; do
    if [[ ${!key:-} =~ ^https?://[a-zA-Z0-9.-]+(:[0-9]+)?/?$ ]]; then build+=(--build-arg "$key=${!key}"); fi
done

printf '%s\n' 'CraftOS-Lab-Phase: application-build'
echo 'Web und Backend im Container bauen. Der erste Start kann mehrere Minuten dauern.'
echo "Build-Fortschritt in einem zweiten Terminal: tail -f $scratch/build.log"
build_started=$SECONDS
sources | tar -cf - --null -T - | cli "${build[@]}" --iidfile "$scratch/image" -f infrastructure/docker/Lab.Containerfile - > "$scratch/build.log" 2>&1 ||
    { tail -15 "$scratch/build.log" >&2; fail 'Container-Build fehlgeschlagen. Paketquellen und Speicherplatz prüfen.'; }
image=$(<"$scratch/image")
if $routing; then
    printf '%s\n' 'CraftOS-Lab-Phase: routing-integrity'
    fixture=src/Modules/Scheduling/Infrastructure/Routing/monaco.osm.gz
    printf '%s  %s\n' fd6ffdb9864af38dae1126246647f93716a7f013b1364186982b820600e12f62 "$fixture" \
        | sha256sum --check --status - || fail 'Prüfsumme der lokalen Karte stimmt nicht.'
    printf '%s  %s\n' 337f78a5e5192f58e87bdf2b80aa506e4e874ffe8455cb8bceff05aeadc41895 infrastructure/routing/monaco.osm.pbf \
        | sha256sum --check --status - || fail 'Prüfsumme der OSRM-Karte stimmt nicht.'
    printf '%s\n' 'CraftOS-Lab-Phase: routing-build'
    echo 'OSRM aus Quellen bauen. Der erste Build kann länger dauern. Kartendaten © OpenStreetMap-Mitwirkende, ODbL 1.0.'
    echo "OSRM-Fortschritt: tail -f $scratch/router.log"
    tar -cf - infrastructure/routing/{Containerfile,sources.lock,prepare.sh,build.sh,package.sh,OSRM-LICENSE.txt,NOTICE.txt,monaco.osm.pbf} \
        infrastructure/routing/rapidjson.sh tools/probes/p05-11/{rapidjson.patch,check.cpp} \
        infrastructure/routing/region-proof/{SHA256SUMS,prove.sh,verify_table.cpp,covered.osm.pbf,clipped.osm.pbf,covered.addresses.json,clipped.addresses.json} \
        | cli "${build[@]}" --iidfile "$scratch/router" -f infrastructure/routing/Containerfile - \
            > "$scratch/router.log" 2>&1 || {
                # Preserve only a single exact phase marker in the bounded final
                # log window, even if cleanup removes the private build log.
                tail -c 65536 "$scratch/router.log" | awk -v clipped="$(size=$(wc -c < "$scratch/router.log" 2>/dev/null) && printf "%s" "$size")" '
                    index($0, "CraftOS-Lab-RoutingCause:") { invalid=1 }
                    index($0, "CraftOS-Routing-Failure") { reserved++ }
                    index($0, "CraftOS-Routing-Failure:") {
                        count++
                        if ($0 ~ /^CraftOS-Routing-Failure: (prepare\.(setup|index|install|sources|download(\.(one|two|three|four|five|six))?|verify|headers)|compile\.(extract|configure|ninja|verify))$/) marker=$2
                        else invalid=1
                    }
                    END {
                        # A bounded tail cannot establish whole-log uniqueness.
                        if (marker ~ /^prepare\.download\./ &&
                            (clipped !~ /^[0-9]+$/ || clipped > 65536 || reserved != 1))
                            marker="prepare.download"
                        if (count == 1 && !invalid) print "CraftOS-Lab-RoutingCause: " marker
                    }' >&2 || true
                # A child log cannot impersonate the launcher-normalized marker,
                # even if it embeds control characters or a partial line prefix.
                tail -15 "$scratch/router.log" | awk '!index($0, "CraftOS-Lab-RoutingCause:")' >&2 || true
                fail 'OSRM-Build fehlgeschlagen.'
            }
fi
startup_started=$SECONDS
printf '%s\n' 'CraftOS-Lab-Phase: database-image'
postgres=$(awk '/^  postgres:$/ {getline; print $2}' infrastructure/docker/compose.dev.yaml)
[[ $postgres =~ ^docker.io/library/postgres@sha256:[0-9a-f]{64}$ ]] || fail 'PostgreSQL-Image prüfen.'
if ! cli image inspect "$postgres" >/dev/null 2>&1; then
    cli pull "$postgres" >/dev/null 2>&1 ||
        fail 'Das PostgreSQL-Image konnte nicht geladen werden. Bitte Netzwerk, Zugriff auf Docker Hub und freien Speicherplatz prüfen.'
fi
printf '%s\n' 'CraftOS-Lab-Phase: database-start'
echo 'Frische Testdatenbank starten …'
started=1
cli network create --label "$label" "$run" >/dev/null
options=(-d --label "$label" --cap-drop=ALL --security-opt=no-new-privileges)
# PostgreSQL and Kestrel listen only inside this run's shared network namespace.
cli run "${options[@]}" --name "$pg" --network "$run" -p 127.0.0.1::4173 --user postgres \
    --tmpfs /var/lib/postgresql:rw,noexec,nosuid,nodev,size=512m,mode=1777 \
    -e PGDATA=/var/lib/postgresql/lab -e POSTGRES_DB=craftos \
    -e 'POSTGRES_INITDB_ARGS=--locale=C --encoding=UTF8 --auth-local=peer --auth-host=scram-sha-256' \
    --entrypoint sh "$postgres" -ec 'POSTGRES_PASSWORD=$(openssl rand -hex 32); export POSTGRES_PASSWORD
        exec docker-entrypoint.sh postgres -c listen_addresses=127.0.0.1' >/dev/null
address=$(cli port "$pg" 4173/tcp)
[[ $address =~ ^127\.0\.0\.1:[0-9]+$ ]] || fail 'Kein eindeutiger lokaler Web-Port.'
wait_for() {
    local container=$1 timeout=$2
    shift 2
    local until_time=$((SECONDS + timeout))
    until cli exec "$container" "$@" >/dev/null 2>&1; do
        if [[ $(cli inspect --format '{{.State.Running}}' "$container") != true || $SECONDS -gt $until_time ]]; then
            [[ $container != "$app" ]] || cli logs "$app" >&2
            fail "Start von $container fehlgeschlagen."
        fi
        sleep 1
    done
}
wait_for "$pg" 90 pg_isready -q -h 127.0.0.1 -U postgres -d craftos
profile_args=()
if $routing; then
    printf '%s\n' 'CraftOS-Lab-Phase: routing-start'
    cli run "${options[@]}" --name "$router" --network "container:$pg" --read-only \
        --pids-limit 64 "$(<"$scratch/router")" >/dev/null
    profile_args=(-e Routing__Profile=monaco-2026-01)
fi
printf '%s\n' 'CraftOS-Lab-Phase: application-start'
cli run "${options[@]}" "${profile_args[@]}" --name "$app" --network "container:$pg" --read-only -e "CRAFTOS_LAB_RUN=$run" \
    --tmpfs /tmp:rw,nosuid,nodev,size=128m,mode=1777 "$image" >/dev/null
wait_for "$app" 60 test -f /tmp/lab/prepared
if $routing; then
    printf '%s\n' 'CraftOS-Lab-Phase: routing-readiness'
    wait_for "$app" 30 python3 -Ic 'import socket; socket.create_connection(("127.0.0.1",5318),1).close()'
    echo 'Lokale Pkw-Fahrzeiten ohne Live-Verkehr unter Nordhafen → Plantafel → Routenfolge prüfen.'
fi
printf '%s\n' 'CraftOS-Lab-Phase: database-setup'
cli exec "$app" cat /tmp/lab/roles.sql | cli exec -i --user postgres "$pg" psql -X -q -w \
    --single-transaction -v ON_ERROR_STOP=1 -U postgres -d craftos -f - >/dev/null 2>&1 ||
    fail 'Datenbankeinrichtung fehlgeschlagen.'
printf '%s\n' 'CraftOS-Lab-Phase: test-seed'
echo 'Migrationen und Beispieldaten einspielen …'
cli exec "$app" touch /tmp/lab/start
wait_for "$app" 360 test -f /tmp/lab/ready
printf '%s\n' 'CraftOS-Lab-Phase: test-metadata'
review_day=$(cli exec "$app" cat /tmp/lab/review-day)
[[ $review_day =~ ^[0-9]{2}\.[0-9]{2}\.[0-9]{4}$ ]] || fail 'Datum des Prüfeinsatzes fehlt.'
month=$(cli exec "$app" cat /tmp/lab/period-month)
[[ $month =~ ^[0-9]{4}-(0[1-9]|1[0-2])$ ]] || fail 'Monat der Zeitprüfung fehlt.'
access=("${engine[@]}" exec "$app" python3 -IB /lab/tools/test_lab.py)
printf -v access_command '%q ' "${access[@]}" --show-access "$run"
printf -v review_command '%q ' "${access[@]}" --show-review-access "$run"
printf -v renew_command '%q ' "${access[@]}" --renew-access "$run"
printf 'Testlabor · Build %d s · Start bis Bereitschaft %d s\n' \
    "$((startup_started - build_started))" "$((SECONDS - startup_started))"
cat <<INFO

CraftOS-Testlabor bereit    http://$address/mandanten
Prüfeinsatz Nordhafen · $review_day · 11:00–12:00 Uhr in Berlin (Ressourcen)

1. In einem zweiten Terminal mit Bash den Zugang für eine Stunde lokal anzeigen:
   ${access_command% }
2. Bei „Testkonto verbinden“ in „Lokaler Zugang“ einfügen und „Verbinden“ wählen.
3. Betrieb wählen:
   Elbwerk · Einkauf und Lager   – Hafenkontor, AU-207, 25 m Mantelleitung, offene Lieferungen
                                  Projektzeiten in PR-52 unter „Soll und Ist“ nach Teilauftrag filtern
   Nordhafen · Einsatzplanung    – Team, Plantafel und Ressourcen für heute
                                  Eigene Zeiten am 15.01.2026 öffnen, ab 12:00 Uhr selbst erfassen
                                  Am 16.01.2026 unter „Eigene Zeiten“ die „Auftragszeiten“ für PR-240 öffnen
   Zeitwerk · Vier Augen         – Eigene Zeiten am 04.05.2027 → Zeitkorrekturen (120 auf 90 Minuten)
   Monatswerk · Monatsfreigabe   – Eigene Zeiten → Eigene Monatszeiten → $month
                                  Monatsstand laden → Monat einreichen
   Wochenwerk · Wochenmodell     – Erstes Konto: Mitarbeitende → Wochenmodelle (Montagsmodell)
   Warnwerk · Arbeitszeitwarnungen – Eigene Zeiten → Tagesauswertung → 03.02.2025 (120 Minuten, Grenze 110)

Für Zeitwerk, Monatswerk, Wochenwerk und Warnwerk im zweiten Browserprofil die gleiche Adresse öffnen.
Diesen Befehl in Bash ausführen und mit dem angezeigten Prüfzugang verbinden:
   ${review_command% }
Zeitwerk → Eigene Zeiten → Zeitkorrekturen prüfen. Im ersten Fenster „Verlauf neu laden“.
Monatswerk → Eigene Zeiten → Monatszeiten prüfen → Genehmigen → Entscheidung speichern.
Im ersten Fenster „Monatsstand laden“ und die Referenz vergleichen.
Wochenwerk im zweiten Fenster → Eigene Zeiten → Tagesauswertung → 18.01.2027 → Tag auswerten.
Im ersten Fenster „Neue Version“ mit Fahrt Nein und Pause Ja speichern.
Zum Verzeichnis → Kim Beispiel (WW-01) → Wochenmodell → Korrigieren → Version 2 speichern.
Im zweiten Fenster erneut auswerten: 105 statt 120 Minuten Ist, −5 statt +10 Minuten.
Warnwerk → Eigene Zeiten → Arbeitszeitwarnungen prüfen → 03.02.2025 → Warnungen laden.
Kenntnisnahme bestätigen und im ersten Fenster den Tag erneut auswerten.
Neue Warnung mit 115 Minuten Grenze ausprobieren → docs/operations/TESTLABOR.md

Optional beide Zugänge für eine Stunde erneuern. Nur der erste neue Wert wird angezeigt.
Den Prüfzugang danach erneut abrufen. Alte Werte verfallen, die Daten bleiben erhalten.
   ${renew_command% }

Zugang privat halten. Strg+C beendet das Labor und verwirft alle Testdaten.
INFO
while [[ $(cli inspect --format '{{.State.Running}}' "$app" "$pg") == $'true\ntrue' ]]; do sleep 2; done
fail 'Ein Testdienst wurde unerwartet beendet.'
