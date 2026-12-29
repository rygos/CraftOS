#!/usr/bin/env bash
# Read-only first-install check and human-readable plan. Never provisions a customer stack.
set -euo pipefail
umask 077
export LC_ALL=C

fail() { printf 'CraftOS: %s\n' "$*" >&2; exit 1; }
usage() {
    cat <<'HELP'
Aufruf: ./install.sh check --engine podman|docker --revision COMMIT
        --backend-dir ABSOLUT --web-dir ABSOLUT --state-dir ABSOLUT
        --https-port PORT --min-free-mib MIB
        [--index ABSOLUT --expected-index-sha256 SHA256]

Aufruf: ./install.sh plan --engine podman|docker --revision COMMIT
        --backend-dir ABSOLUT --web-dir ABSOLUT --state-dir ABSOLUT
        --https-port PORT --min-free-mib MIB --installation UUIDV4
        --index ABSOLUT --expected-index-sha256 SHA256

Der Plan verwendet dieselbe Vorprüfung, verlangt beide Indexoptionen und
eine explizite Installations-ID. Er gibt eine unverbindliche, nicht
ausführbare Übersicht aus; keine Ressourcen werden angelegt.

Beide Indexoptionen gemeinsam aktivieren die zusätzliche Prüfung gegen
einen unabhängig vertrauenswürdig erhaltenen erwarteten Index-Digest.
Ohne sie wird nur die bisherige lokale Kandidatenkonsistenz geprüft.

Nur Vorprüfung für eine leere Installation; kein Start, keine Datenänderung,
keine Produktionsfreigabe. Linux x86_64, normaler Benutzer.
HELP
}
if [[ $# == 1 && ( $1 == -h || $1 == --help ) ]]; then usage; exit 0; fi
mode=${1:-}
if [[ $mode != check && $mode != plan ]]; then usage >&2; exit 2; fi
shift
declare -A args=()
count=0
while (( $# )); do
    (( $# >= 2 )) || fail 'Fehlender Optionswert.'
    case "$1" in
        --engine|--revision|--backend-dir|--web-dir|--state-dir|--https-port|--min-free-mib|--index|--expected-index-sha256) ;;
        --installation) [[ $mode == plan ]] || fail 'Unbekannte Option.' ;;
        *) fail 'Unbekannte Option.' ;;
    esac
    [[ -z ${args[$1]+defined} && -n $2 && $2 != --* ]] || fail 'Doppelte Option oder fehlender Wert.'
    args["$1"]=$2
    count=$((count + 1))
    shift 2
done
for key in --engine --revision --backend-dir --web-dir --state-dir --https-port --min-free-mib; do
    [[ -v args[$key] ]] || fail 'Alle sieben Basisoptionen sind erforderlich.'
done
base_count=7
if [[ $mode == plan ]]; then
    [[ -v args[--installation] && ${args[--installation]} =~ ^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$ ]] ||
        fail 'Plan erfordert eine kanonische UUIDv4 als Installations-ID.'
    [[ -v args[--index] && -v args[--expected-index-sha256] ]] ||
        fail 'Plan erfordert beide Indexoptionen mit unabhängig erwarteter Identität.'
    base_count=8
fi
indexed=false
if [[ -v args[--index] || -v args[--expected-index-sha256] ]]; then
    (( count == base_count + 2 )) || fail 'Beide Indexoptionen müssen zusammen angegeben werden.'
    indexed=true
    [[ ${args[--expected-index-sha256]} =~ ^[0-9a-f]{64}$ ]] ||
        fail 'Vollständiger erwarteter Index-SHA256 erforderlich.'
fi
engine_choice=${args[--engine]}
revision=${args[--revision]}
port=${args[--https-port]}
min_mib=${args[--min-free-mib]}
[[ $engine_choice == podman || $engine_choice == docker ]] || fail 'Engine muss podman oder docker sein.'
[[ $revision =~ ^[0-9a-f]{40}$ ]] || fail 'Vollständige erwartete Commit-SHA (40 kleine Hex-Zeichen) erforderlich.'
[[ $port =~ ^[1-9][0-9]{0,4}$ ]] && (( port >= 1024 && port <= 65535 )) ||
    fail 'HTTPS-Port muss zwischen 1024 und 65535 liegen.'
[[ $min_mib =~ ^[1-9][0-9]{0,6}$ ]] && (( min_mib <= 1048576 )) ||
    fail 'Mindestfreiraum muss zwischen 1 und 1048576 MiB liegen.'
[[ $OSTYPE == linux* && $EUID != 0 && $(uname -m) == x86_64 ]] ||
    fail 'Linux x86_64 und ein normaler Benutzer sind erforderlich.'
for tool in realpath stat cmp sha256sum df awk mktemp timeout env mkdir rm; do
    command -v "$tool" >/dev/null || fail "Benötigtes Systemwerkzeug fehlt: $tool."
done

# Reject noncanonical paths and symbolic links, including path components.
# This is an observation at check time: do not use directories controlled by
# an untrusted concurrent writer, and revalidate within any future installer.
check_dir() {
    local dir=$1 actual
    [[ $dir == /* && $dir != / && $dir != *$'\n'* && $dir != *$'\r'* && $dir != *$'\t'* &&
       -d $dir && ! -L $dir && -r $dir && -x $dir ]] || return 1
    actual=$(realpath -e -- "$dir" 2>/dev/null) || return 1
    [[ $actual == "$dir" ]]
}
check_file() {
    local file=$1
    [[ -f $file && ! -L $file && -r $file && -s $file ]] &&
        [[ $(stat -c '%h' -- "$file" 2>/dev/null) == 1 ]]
}
digest() {
    local line
    line=$(sha256sum < "$1") || return 1
    [[ $line =~ ^([0-9a-f]{64})[[:space:]][[:space:]]-$ ]] || return 1
    printf '%s' "${BASH_REMATCH[1]}"
}

shopt -s dotglob nullglob

# Plan-only observation of fixed names; glob only to check directory counts,
# never open/report discovered names. Metadata checks are not a lock.
# The current check remains unchanged when no plan is requested.
plan_stamp() {
    local path=$1
    # Atime is not part of this observation.
    stat -c '%d:%i:%f:%u:%g:%h:%s:%y:%z' -- "$path" 2>/dev/null
}
plan_snapshot() {
    local dir file index_path=${args[--index]} state_path=${args[--state-dir]} kind suffix
    local -a plan_contents
    # Keep paths printable and bounded without rewriting operator input.
    for dir in "${args[--backend-dir]}" "${args[--web-dir]}" "$state_path" "$index_path"; do
        [[ ${#dir} -le 4096 && ! $dir =~ [[:cntrl:]] ]] || return 1
    done
    check_dir "$state_path" && [[ -O $state_path && -w $state_path && $(stat -c '%a' -- "$state_path" 2>/dev/null) == 700 ]] ||
        return 1
    plan_contents=("$state_path"/*)
    (( ${#plan_contents[@]} == 0 )) || return 1
    plan_stamp "$state_path" || return 1
    for kind in backend-linux-amd64 web; do
        if [[ $kind == web ]]; then dir=${args[--web-dir]}; suffix=tar.gz
        else dir=${args[--backend-dir]}; suffix=oci.tar; fi
        check_dir "$dir" || return 1
        plan_contents=("$dir"/*)
        (( ${#plan_contents[@]} == 3 )) || return 1
        plan_stamp "$dir" || return 1
        for file in "craftos-$kind-$revision.$suffix" BUILD-INFO.txt SHA256SUMS; do
            check_file "$dir/$file" || return 1
            plan_stamp "$dir/$file" || return 1
        done
    done
    [[ $index_path == /* && $(realpath -e -- "$index_path" 2>/dev/null) == "$index_path" ]] &&
        check_file "$index_path" || return 1
    plan_stamp "$index_path" || return 1
}
if [[ $mode == plan ]]; then
    plan_before=$(plan_snapshot) || fail 'Plan nur mit leerem privatem Zustand und exakten kanonischen Kandidatendateien möglich.'
fi

# Derive the exact index bytes ourselves. Never parse names or sizes from the
# supplied candidate index, nor grant authenticity from a sibling checksum.
index_lines=()
if $indexed; then
    index=${args[--index]}
    [[ $index == /* && $index != *$'\n'* && $index != *$'\r'* && $index != *$'\t'* ]] &&
        check_file "$index" &&
        [[ $(realpath -e -- "$index" 2>/dev/null) == "$index" ]] ||
        fail 'Index muss eine absolute kanonische reguläre Datei ohne Verknüpfungen sein.'
    size=$(stat -c '%s' -- "$index" 2>/dev/null) || fail 'Indexgröße nicht prüfbar.'
    [[ $size =~ ^[1-9][0-9]{0,3}$ ]] && (( size <= 4096 )) ||
        fail 'Indexgröße außerhalb der Kandidatengrenze.'
    hash=$(digest "$index" 2>/dev/null) || fail 'Index konnte nicht gehasht werden.'
    [[ $hash == "${args[--expected-index-sha256]}" ]] ||
        fail 'Index stimmt nicht mit unabhängig vorgegebenem Digest überein.'
    index_lines=('format=craftos-install-index-v1' 'profile=candidate-only'
                 "revision=$revision" 'platform=linux/amd64')
fi

verify_bundle() {
    local kind=$1 dir=$2 suffix=$3 folder=$4 archive file actual_hash info_hash size hashes
    local -a sizes=()
    local -a contents
    check_dir "$dir" || fail "$kind: absolutes lesbares Paketverzeichnis ohne Verknüpfungen erforderlich."
    contents=("$dir"/*)
    (( ${#contents[@]} == 3 )) || fail "$kind: genau drei Kandidatendateien erforderlich."
    archive="craftos-$kind-$revision.$suffix"
    for file in "$archive" BUILD-INFO.txt SHA256SUMS; do
        check_file "$dir/$file" || fail "$kind: erwartete reguläre Kandidatendatei fehlt oder ist ungeeignet."
        if $indexed; then
            size=$(stat -c '%s' -- "$dir/$file" 2>/dev/null) || fail "$kind: Dateigröße nicht prüfbar."
            [[ $size =~ ^[1-9][0-9]{0,9}$ ]] ||
                fail "$kind: Dateigröße außerhalb der Kandidatengrenze."
            if [[ $file == "$archive" ]]; then
                (( size <= 8589934592 )) || fail "$kind: Archiv zu groß."
            else
                (( size <= 4096 )) || fail "$kind: Metadaten zu groß."
            fi
            sizes+=("$size")
        fi
    done
    # Compare exact expected format instead of evaluating paths from a manifest.
    cmp -s -- "$dir/BUILD-INFO.txt" <(
        printf 'version=%s\ncommit=%s\nartifact=%s\n' "$revision" "$revision" "$archive"
    ) || fail "$kind: BUILD-INFO passt nicht zur erwarteten Revision."
    actual_hash=$(digest "$dir/$archive" 2>/dev/null) || fail "$kind: Archiv konnte nicht gehasht werden."
    info_hash=$(digest "$dir/BUILD-INFO.txt" 2>/dev/null) || fail "$kind: BUILD-INFO konnte nicht gehasht werden."
    cmp -s -- "$dir/SHA256SUMS" <(
        printf '%s  %s\n%s  BUILD-INFO.txt\n' "$actual_hash" "$archive" "$info_hash"
    ) || fail "$kind: Prüfsumme oder exaktes Manifest stimmt nicht."
    if $indexed; then
        hashes=$(digest "$dir/SHA256SUMS" 2>/dev/null) || fail "$kind: Manifest konnte nicht gehasht werden."
        index_lines+=("$(printf 'member=%s/%s\t%s\t%s' "$folder" "$archive" "${sizes[0]}" "$actual_hash")"
                      "$(printf 'member=%s/BUILD-INFO.txt\t%s\t%s' "$folder" "${sizes[1]}" "$info_hash")"
                      "$(printf 'member=%s/SHA256SUMS\t%s\t%s' "$folder" "${sizes[2]}" "$hashes")")
    fi
}

verify_bundle backend-linux-amd64 "${args[--backend-dir]}" oci.tar backend
verify_bundle web "${args[--web-dir]}" tar.gz web
if $indexed; then
    cmp -s -- "$index" <(printf '%s\n' "${index_lines[@]}") ||
        fail 'Index ist nicht der exakte kanonische Kandidatenindex.'
    # Verify the same exact expected bytes against the trusted digest as well.
    # This avoids trusting a different manifest substituted between checks.
    expected=$(printf '%s\n' "${index_lines[@]}" | sha256sum) ||
        fail 'Erwarteter Index konnte nicht gehasht werden.'
    [[ $expected == "${args[--expected-index-sha256]}  -" ]] ||
        fail 'Kanonischer Index stimmt nicht mit unabhängig vorgegebenem Digest überein.'
    printf '%s\n' 'Kandidatenindex: sechs Dateien, Revision, Größen und unabhängiger Digest geprüft.'
else
    printf '%s\n' 'Nur lokale Kandidatenkonsistenz geprüft (kein unabhängiger Index-Digest).'
fi
printf '%s\n' 'Host/Migrator- und Web-Kandidat: erwartete Revision und Prüfsummen stimmen.'

state=${args[--state-dir]}
check_dir "$state" && [[ -O $state && -w $state && $(stat -c '%a' -- "$state" 2>/dev/null) == 700 ]] ||
    fail 'Datenverzeichnis muss bereits existieren, absolut, ohne Verknüpfungen und privat (0700) im Besitz des Benutzers sein.'
contents=("$state"/*)
(( ${#contents[@]} == 0 )) || fail 'Datenverzeichnis ist nicht leer. Nur Erstinstallation prüfen, kein Upgrade.'
free_kib=$(df -k --output=avail -- "$state" 2>/dev/null | awk '
    NR==1 { if (NF!=1 || $1!="Avail") bad=1; next }
    NR==2 { if (NF!=1 || $1 !~ /^[0-9]+$/) bad=1; else value=$1; next }
    { bad=1 }
    END { if (bad || NR!=2) exit 1; print value }
') || fail 'Freier Speicherplatz konnte nicht geprüft werden.'
[[ $free_kib =~ ^(0|[1-9][0-9]{0,17})$ ]] || fail 'Unerwartete Speicherplatz-Angabe.'
(( free_kib >= min_mib * 1024 )) || fail 'Vorgegebener Mindestfreiraum nicht vorhanden.'
printf '%s\n' 'Leeres privates Datenverzeichnis und vorgegebener Mindestfreiraum: geprüft.'

# Inspect both address families. Do not bind, reserve, stop or probe a service.
# Any socket using the requested local port conservatively counts as busy.
port_hex=$(printf '%04X' "$port")
port_status=0
awk -v port="$port_hex" '
    FNR==1 {
        files++
        width=(files==1 ? 8 : 32)
        if ($1!="sl" || $2!="local_address" ||
            ($3!="rem_address" && $3!="remote_address") || $4!="st") bad=1
        next
    }
    {
        if (NF<4 || $1 !~ /^[0-9]+:$/ ||
            $4 !~ /^[0-9A-Fa-f][0-9A-Fa-f]$/) { bad=1; next }
        n=split($2,a,":")
        if (n!=2 || length(a[1])!=width || a[1] !~ /^[0-9A-Fa-f]+$/ ||
            a[2] !~ /^[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]$/) { bad=1; next }
        if (toupper(a[2])==port) busy=1
    }
    END {
        if (bad || files!=2) exit 2
        if (busy) exit 1
    }
' /proc/net/tcp /proc/net/tcp6 >/dev/null 2>&1 || port_status=$?
case $port_status in
    0) printf '%s\n' 'HTTPS-Port: derzeit kein lokaler TCP-Eintrag gefunden (nicht reserviert).' ;;
    1) fail 'HTTPS-Port bereits in Verwendung.' ;;
    *) fail 'Lokaler TCP-Portstatus (IPv4/IPv6) konnte nicht eindeutig geprüft werden.' ;;
esac

# Read-only CLI operations with a private empty client profile.
# Never use an inherited remote endpoint or registry credentials.
[[ -n ${HOME:-} && -d $HOME ]] || fail 'Benutzerverzeichnis fehlt.'
scratch=$(mktemp -d /tmp/craftos-install-check.XXXXXXXXXX) || fail 'Privates Prüfverzeichnis konnte nicht erstellt werden.'
cleanup() { rm -rf -- "$scratch"; }
trap cleanup EXIT
trap 'exit 1' INT TERM HUP
mkdir -- "$scratch/docker"
printf '{}\n' > "$scratch/auth.json"
profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=/run/user/$EUID"
         "DOCKER_CONFIG=$scratch/docker" "REGISTRY_AUTH_FILE=$scratch/auth.json" LC_ALL=C)
cli() { timeout --kill-after=2s 15s "${profile[@]}" "${engine[@]}" "$@" 2>/dev/null; }

if [[ $engine_choice == podman ]]; then
    command -v podman >/dev/null || fail 'Podman fehlt.'
    engine=(podman --remote=false)
    product=$(cli --version) || fail 'Lokales Podman nicht erreichbar.'
    [[ $product =~ ^podman\ version\ [0-9]+\.[0-9]+\.[0-9]+([+.-][a-zA-Z0-9.-]+)?$ ]] ||
        fail 'Podman-Version nicht eindeutig.'
    info=$(cli info --format '{{.Host.Security.Rootless}} {{.Host.OS}} {{.Host.Arch}} {{.Host.ServiceIsRemote}}') ||
        fail 'Lokale Podman-Informationen nicht verfügbar.'
    [[ $info == 'true linux amd64 false' ]] || fail 'Rootless-Podman auf Linux/amd64 erforderlich.'
    printf '%s\n' 'Lokales Rootless-Podman/amd64: geprüft.'
else
    command -v docker >/dev/null || fail 'Docker fehlt.'
    selected=false
    # Same local endpoints as the lab; never use Docker contexts or DOCKER_HOST.
    for socket in "/run/user/$EUID/docker.sock" /var/run/docker.sock; do
        [[ -S $socket && ! -L $socket ]] || continue
        engine=(docker --host "unix://$socket")
        product=$(cli --version) || continue
        [[ $product == 'Docker version '* ]] || continue
        version=$(cli version --format '{{.Server.Version}}') || continue
        [[ $version =~ ^([0-9]{1,4})\.[0-9]{1,4}\.[0-9]{1,4}(\+[a-zA-Z0-9.-]+)?$ ]] || continue
        major=${BASH_REMATCH[1]}
        (( 10#$major >= 28 )) || continue
        info=$(cli version --format '{{.Server.Os}} {{.Server.Arch}}') || continue
        [[ $info == 'linux amd64' ]] || continue
        selected=true
        break
    done
    $selected || fail 'Echte lokale Docker Engine >=28 auf Linux/amd64 mit zugänglichem Unix-Socket erforderlich.'
    printf '%s\n' 'Lokale Docker Engine >=28/amd64: geprüft.'
fi

if [[ $mode == plan ]]; then
    plan_after=$(plan_snapshot) || fail 'Plan-Eingaben oder leerer Zustand haben sich während der Prüfung geändert.'
    [[ $plan_after == "$plan_before" ]] ||
        fail 'Plan-Eingaben oder leerer Zustand haben sich während der Prüfung geändert.'
    installation=${args[--installation]}
    resource="craftos-${installation//-/}"
    printf '\n%s\n' 'Installationsplan (Kandidat, nicht ausführbar, noch nicht installiert)'
    printf 'Installations-ID: %s\nEngine (lokal beobachtet): %s\nRevision: %s\nErwarteter Index-SHA256: %s\n' \
        "$installation" "$engine_choice" "$revision" "${args[--expected-index-sha256]}"
    printf 'Privater leerer Zustandsordner (Shell-escaped Anzeige): %q\n' "$state"
    printf 'Mindestfreiraum: %s MiB\n' "$min_mib"
    printf 'Vorgesehene Ressourcen (Namen/Labels nicht in der Engine überprüft):\n'
    printf '  Privates Netzwerk: %s-private; DB-DNS: postgres; Egress-Isolation noch zu bestätigen.\n' "$resource"
    printf '  Dienste: %s-postgres, %s-migrator, %s-host\n' "$resource" "$resource" "$resource"
    printf '  Persistente Volumes: %s-pgdata -> /var/lib/postgresql\n' "$resource"
    printf '                       %s-identity-keys -> /run/craftos/host/identity-keys\n' "$resource"
    printf '  Labels: org.craftos.installation=%s; org.craftos.profile=synthetic-candidate-only\n' "$installation"
    printf '  HTTPS: 127.0.0.1:%s -> 8443 (direkt, keine öffentliche Bindung); DB/Migrator ohne Host-Port.\n' "$port"
    cat <<'PLAN'
Vorgesehene getrennte Konfiguration (relative Pfade, noch nicht angelegt):
  PostgreSQL: config/postgres/server.crt, secrets/postgres/server.key;
              secrets/db-bootstrap/postgres-password nur bei Initialisierung.
  Migrator (1654:1654): secrets/migrator/migration.conn, eigene Lesefreigabe
                        und config/postgres/ca.crt; einmaliger Betreiberlauf.
  Host (1654:1654): secrets/host/runtime.conn, config/postgres/ca.crt,
                    config/host/https.crt, secrets/host/https.key; eigenes
                    persistentes Identitätsschlüssel-Volume.
  DB-Verbindung: postgres:5432/craftos mit VerifyFull, passendem DNS-Zertifikat
                 und expliziter CA. Keine zusätzlichen Laufzeitrechte.
Kein Zustand, keine Secrets, Container, Volumes oder Netzwerke angelegt.
Nur privates temporäres Prüfprofil für lesende Engine-Abfragen.
Die konkrete Secret-/UID-Abbildung und produktive Mount-Strategie sind
noch nicht festgelegt. Die Namen können mit vorhandenen Ressourcen
kollidieren; vor Aktivierung muss die echte Engine erneut geprüft werden.
Offen: unabhängige Herkunft/Freigabe, geprüfte Images (BL-004), sichere
Betreiber-Erstverwaltung, Web- und Dokumentbetrieb, vollständige
verschlüsselte Sicherung, Wiederherstellung, Upgrade- und Feldtestfreigabe.
PLAN
    printf '%s\n' 'Plan erstellt – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.'
else
    printf '%s\n' 'Vorprüfung bestanden – nicht installiert, kein Dienst gestartet, keine Produktionsfreigabe.'
fi
printf '%s\n' 'Prüfsummen sind Integritätsbelege, keine Signatur. Speicher-/Portprüfung ist eine Momentaufnahme.'
