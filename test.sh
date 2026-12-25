#!/usr/bin/env bash
# Isolated local demo from this checkout. All application tools run in containers.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"

fail() { printf 'CraftOS: %s\n' "$*" >&2; exit 1; }
usage() { echo 'Aufruf: ./test.sh [--routing|--feedback-preview] [--engine podman|docker]'; }
choice=auto
routing=false
preview=false
if [[ ${1:-} == --feedback-preview ]]; then preview=true; shift
elif [[ ${1:-} == --routing ]]; then routing=true; shift; fi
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
preview_name="$run-feedback"
preview_attempted=false
preview_container=""
preview_image=""
preview_scratch_identity=""
engine=()
cli() { "${engine[@]}" "$@"; }

# Preview cleanup concerns only the unique run label/name and exact image.
# A cached image is never tagged or removed by this mode.
preview_owned() {
    local id=$1 details observed name owner image
    [[ $id =~ ^[a-f0-9]{64}$ ]] || return 1
    details=$(cli inspect --format '{{.Id}} {{.Name}} {{index .Config.Labels "org.craftos.lab"}} {{.Image}}' "$id" 2>/dev/null) || return 1
    read -r observed name owner image <<< "$details"
    [[ $observed == "$id" && ${name#/} == "$preview_name" && $owner == "$run" &&
       ${image#sha256:} == "${preview_image#sha256:}" && -n $preview_image ]]
}
preview_cleanup() {
    local ids
    ids=$(cli ps -a --no-trunc --filter "label=$label" --format '{{.ID}}' 2>/dev/null) || return 1
    if [[ -n $ids ]]; then
        [[ $ids =~ ^[a-f0-9]{64}$ && ( -z $preview_container || $ids == "$preview_container" ) ]] &&
            preview_owned "$ids" || return 1
        cli rm -f "$ids" >/dev/null 2>&1 || return 1
    fi
    ids=$(cli ps -a --no-trunc --filter "label=$label" --format '{{.ID}}' 2>/dev/null) || return 1
    [[ -z $ids ]]
}

cleanup() {
    local status=$? container owner
    trap - EXIT
    trap '' INT TERM HUP
    set +e
    if ! $preview && [[ -n ${started:-} ]]; then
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
    if $preview_attempted && ! preview_cleanup; then
        printf '%s\n' 'Vorschau: genaue Containerbereinigung konnte nicht bestätigt werden.' >&2
        status=1
    fi
    # mktemp created this private CLI profile for this invocation alone.
    if $preview; then
        if [[ $scratch == /tmp/craftos-lab.* && -d $scratch && ! -L $scratch &&
              -n $preview_scratch_identity && $(stat -c "%d:%i:%u:%a" -- "$scratch" 2>/dev/null) == "$preview_scratch_identity" ]] &&
            rm -rf -- "$scratch" && [[ ! -e $scratch && ! -L $scratch ]]; then :
        else
            printf '%s\n' 'Vorschau: private temporäre Dateien konnten nicht sicher entfernt werden.' >&2
            status=1
        fi
    else
        rm -rf -- "${scratch:?}"
    fi
    exit "$status"
}
trap cleanup EXIT
if $preview; then trap 'exit 130' INT; else trap 'exit 0' INT; fi
trap 'exit 143' TERM HUP
if $preview; then
    [[ -d $scratch && ! -L $scratch && -O $scratch && $(stat -c '%a' -- "$scratch") == 700 ]] ||
        fail 'Privates Vorschau-Verzeichnis nicht bestätigt.'
    preview_scratch_identity=$(stat -c '%d:%i:%u:%a' -- "$scratch") ||
        fail 'Privates Vorschau-Verzeichnis nicht bestätigt.'
fi

printf '%s\n' 'CraftOS-Lab-Phase: engine'
# No remote engine, inherited registry credentials or Compose project.
profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/run/user/$EUID}"
         "DOCKER_CONFIG=$scratch/docker" "REGISTRY_AUTH_FILE=$scratch/auth.json")
mkdir "$scratch/docker"
printf '{}\n' > "$scratch/auth.json"
if $preview; then
    # A nonempty auth map with an empty public-registry entry prevents the
    # Docker CLI from auto-discovering an installed user credential helper.
    printf '%s\n' '{"auths":{"mcr.microsoft.com":{}}}' > "$scratch/docker/config.json"
fi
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

# Standalone synthetic preview: no normal lab build, database, network,
# credential provisioning, routing, ports, bind mounts or user-supplied files.
if $preview; then
    probe=tools/probes/feedback-import
    preview_files=(
        global.json Directory.Build.props infrastructure/docker/FeedbackPreview.Containerfile
        "$probe/CraftOS.FeedbackPreview.csproj" "$probe/packages.lock.json" "$probe/Program.cs" "$probe/check-isolation.sh"
        "$probe/Fixtures/prior.csv" "$probe/Fixtures/clean.csv" "$probe/Fixtures/repeats.csv"
        "$probe/Fixtures/conflict.csv" "$probe/Fixtures/invalid.csv"
        src/Integrations/Tabular/ConnectorCheckpointV1.cs
        src/Integrations/Tabular/CraftOS.Integrations.csproj
        src/Integrations/Tabular/DatanormFile.cs
        src/Integrations/Tabular/Edifact.cs
        src/Integrations/Tabular/FeedbackCompletionCsvV1.cs
        src/Integrations/Tabular/FeedbackCompletionReconciliationV1.cs
        src/Integrations/Tabular/FeedbackSourceV1.cs
        src/Integrations/Tabular/IdsXml.cs
        src/Integrations/Tabular/SupplierCatalog.cs
        src/Integrations/Tabular/TabularFile.cs
        src/Integrations/Tabular/TestTradePartner.cs
        src/Integrations/Tabular/TradeAdapters.cs
        src/Integrations/Tabular/TradeCarts.cs
        src/Integrations/Tabular/TradeDocuments.cs
        src/Integrations/Tabular/TradeXml.cs
        src/Integrations/Tabular/WholesalePrices.cs
        src/Integrations/Tabular/Workbook.cs
        src/Integrations/Tabular/packages.lock.json
    )
    preview_dirs=(
        infrastructure infrastructure/docker src src/Integrations src/Integrations/Tabular
        tools tools/probes "$probe" "$probe/Fixtures"
    )
    # This fixed allowlist intentionally omits newly appearing/untracked
    # source files. A future source inventory change needs explicit review.
    repo_root=$(pwd -P)
    [[ $repo_root == "$(pwd -L)" && $repo_root == /* && $repo_root != / ]] ||
        fail 'Kanonischer Vorschau-Quellpfad nicht bestätigt.'
    regular_preview_leaf() {
        local base=$1 relative=$2 leaf parent
        leaf="$base/$relative"
        [[ -f $leaf && ! -L $leaf && $(stat -c '%h' -- "$leaf" 2>/dev/null) == 1 ]] || return 1
        parent=${leaf%/*}
        while [[ $parent != / ]]; do
            [[ -d $parent && ! -L $parent ]] || return 1
            parent=${parent%/*}
            [[ -n $parent ]] || parent=/
        done
    }
    command -v sha256sum >/dev/null || fail 'sha256sum fehlt.'
    source_stamps=()
    source_hashes=()
    for path in "${preview_files[@]}"; do
        regular_preview_leaf "$repo_root" "$path" || fail 'Vorschau-Quellen müssen reguläre Dateien sein.'
        stamp=$(stat -c '%d:%i:%h:%s:%y:%z' -- "$repo_root/$path" 2>/dev/null) ||
            fail 'Vorschau-Quellidentität nicht bestätigt.'
        source_stamps+=("$stamp")
        digest=$(sha256sum < "$repo_root/$path" 2>/dev/null) || fail 'Vorschau-Quellinhalt nicht bestätigt.'
        digest=${digest%% *}
        [[ $digest =~ ^[a-f0-9]{64}$ ]] || fail 'Vorschau-Quellinhalt nicht bestätigt.'
        source_hashes+=("$digest")
    done

    # Verify a private staged copy before any bytes enter the engine.
    # Altered example files are not accepted as a general import source.
    stage="$scratch/preview-context"
    mkdir -m 700 -- "$stage"
    if ! (unset TAR_OPTIONS; tar -C "$repo_root" --no-recursion -cf - -- "${preview_files[@]}" |
            tar -xf - -C "$stage" --no-same-owner --no-same-permissions) >"$scratch/preview-stage.log" 2>&1; then
        fail 'Synthetische Vorschau-Quellen unvollständig.'
    fi
    for index in "${!preview_files[@]}"; do
        path=${preview_files[index]}
        regular_preview_leaf "$repo_root" "$path" && regular_preview_leaf "$stage" "$path" ||
            fail 'Vorschau-Quelldateien geändert oder verknüpft.'
        stamp=$(stat -c '%d:%i:%h:%s:%y:%z' -- "$repo_root/$path" 2>/dev/null) ||
            fail 'Vorschau-Quellidentität nicht bestätigt.'
        [[ $stamp == "${source_stamps[index]}" ]] || fail 'Vorschau-Quellen während des Kopierens geändert.'
        original=$(sha256sum < "$repo_root/$path" 2>/dev/null) || fail 'Vorschau-Quellinhalt nicht bestätigt.'
        staged=$(sha256sum < "$stage/$path" 2>/dev/null) || fail 'Vorschau-Kopie nicht bestätigt.'
        [[ ${original%% *} == "${source_hashes[index]}" && ${staged%% *} == "${source_hashes[index]}" ]] ||
            fail 'Vorschau-Quellinhalt während des Kopierens geändert.'
    done
    find "$stage" -mindepth 1 -print0 >"$scratch/preview-files" 2>/dev/null ||
        fail 'Vorschau-Dateiliste nicht bestätigt.'
    file_count=0
    dir_count=0
    while IFS= read -r -d '' entry; do
        relative=${entry#"$stage/"}
        [[ $relative != "$entry" && ! -L $entry ]] || fail 'Vorschau-Quellen nicht bestätigt.'
        matched=false
        if [[ -d $entry ]]; then
            for path in "${preview_dirs[@]}"; do
                if [[ $relative == "$path" ]]; then matched=true; break; fi
            done
            dir_count=$((dir_count + 1))
        elif [[ -f $entry && $(stat -c '%h' -- "$entry" 2>/dev/null) == 1 ]]; then
            for path in "${preview_files[@]}"; do
                if [[ $relative == "$path" ]]; then matched=true; break; fi
            done
            file_count=$((file_count + 1))
        fi
        $matched || fail 'Vorschau-Dateiliste enthält unerwartete Einträge.'
    done < "$scratch/preview-files"
    [[ $file_count == "${#preview_files[@]}" && $dir_count == "${#preview_dirs[@]}" ]] ||
        fail 'Vorschau-Dateiliste unvollständig.'
    if ! (cd "$stage" && sha256sum --check --status <<'CHECKSUMS'
e92cd4a2df0febfbc2a427a4fb3bd9c9da9d23d1cd3a921415c31e8916723f55  tools/probes/feedback-import/Fixtures/prior.csv
0d98d548ce82cd98f874bbb6e753580c06b63c298cb4e24af31057c6da31416c  tools/probes/feedback-import/Fixtures/clean.csv
7cbb41a4c7113f55d3435b70d5ab3631b9dc256e44c43e45e69958cea9253ded  tools/probes/feedback-import/Fixtures/repeats.csv
5771a884c67242b6fb2d3f50a9e834995e90dc7e91f7410524be47be2e26a071  tools/probes/feedback-import/Fixtures/conflict.csv
aefb3b1938733611b6855d1ab95b5f2e18b7bb6e0bf6f53dcf5b4b07a7d5a638  tools/probes/feedback-import/Fixtures/invalid.csv
CHECKSUMS
    ) 2>/dev/null; then
        fail 'Nur die unveränderten synthetischen Beispieldateien sind zulässig.'
    fi

    # Do not pull or ask a registry for credentials in the preview launcher.
    # Both exact public bases must already be in this selected local store.
    if [[ $(cli --version) == 'podman version '* ]]; then
        # The Buildah default mounts.conf precedence below is reviewed for
        # this exact Podman version; other versions require separate proof.
        [[ $(cli --version) == 'podman version 4.9.3' ]] ||
            fail 'Vorschau: derzeit ist Podman 4.9.3 geprüft; alternativ lokales Docker wählen.'
        preview_engine=podman
        pull_option=(--pull=never)
        # A local containers/image default mounts.conf can automatically
        # bind subscription/secret files. Use an explicit empty private
        # list for preview only; do not alter global config or hooks.
        # The global Podman flag does not configure Buildah's build-time
        # default mounts. With this sanitized HOME-only profile, the first
        # existing rootless mounts.conf must contain only blanks/comments.
        # Never inspect any referenced target or alter host configuration.
        build_mounts_safe() {
            local candidate parent size
            [[ $HOME == /* && $HOME != / && -d /etc && ! -L /etc && -r /etc && -x /etc ]] || return 1
            # This exact vendored subscription implementation can also add
            # a FIPS mount independently of mounts.conf. Refuse rather than
            # disabling the host's FIPS policy.
            [[ ! -e /etc/system-fips && ! -L /etc/system-fips ]] || return 1
            for candidate in "$HOME/.config/containers/mounts.conf" /etc/containers/mounts.conf /usr/share/containers/mounts.conf; do
                parent=${candidate%/*}
                while [[ $parent != / ]]; do
                    [[ ! -L $parent ]] || return 1
                    if [[ -e $parent ]]; then
                        [[ -d $parent && -r $parent && -x $parent ]] || return 1
                    fi
                    parent=${parent%/*}
                    [[ -n $parent ]] || parent=/
                done
                [[ ! -L $candidate ]] || return 1
                if [[ -e $candidate ]]; then
                    [[ -f $candidate && -r $candidate && $(stat -c '%h' -- "$candidate" 2>/dev/null) == 1 ]] || return 1
                    size=$(stat -c '%s' -- "$candidate" 2>/dev/null) || return 1
                    [[ $size =~ ^[0-9]+$ && $size -le 65536 ]] || return 1
                    LC_ALL=C awk '!/^[[:space:]]*($|#)/ { unsafe=1 } END { exit unsafe ? 1 : 0 }' "$candidate"                         >/dev/null 2>&1 || return 1
                    return 0
                fi
            done
            return 0
        }
        build_mounts_safe || fail 'Vorschau: nichtleere oder unklare Podman-Build-Standardmounts sind nicht zulässig.'
        : > "$scratch/preview-mounts.conf"
        # This version's attributed-string parser explicitly clears inherited
        # optional arrays when append=false in the final override file.
        # Leave all mandatory security settings and hooks unchanged.
        cat > "$scratch/preview-containers.conf" <<'CONFIG'
[containers]
volumes=[{append=false}]
mounts=[{append=false}]
devices=[{append=false}]
CONFIG
        engine=("${profile[@]}" "CONTAINERS_CONF_OVERRIDE=$scratch/preview-containers.conf" \
            podman --remote=false --default-mounts-file "$scratch/preview-mounts.conf")
        cli info --format '{{.Host.Security.Rootless}}' >"$scratch/preview-engine.log" 2>&1 ||
            fail 'Podman ohne automatische Host-Mounts nicht bestätigt.'
        [[ $(<"$scratch/preview-engine.log") == true ]] ||
            fail 'Rootless Podman für die Vorschau nicht bestätigt.'
    elif [[ $(cli --version) == 'Docker version '* ]]; then
        preview_engine=docker
        pull_option=(--pull=false)
    else
        fail 'Vorschau-Engine nicht bestätigt.'
    fi
    bases=(
        mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e
        mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
    )
    for base in "${bases[@]}"; do
        digests=$(cli image inspect --format '{{range .RepoDigests}}{{println .}}{{end}}' "$base" 2>/dev/null) || digests=""
        found=false
        while IFS= read -r digest; do
            if [[ $digest == "$base" ]]; then found=true; break; fi
        done <<< "$digests"
        if ! $found; then
            printf '%s\n' 'Fehlendes festgelegtes öffentliches Basisimage. Einmalig separat in die lokale Engine laden:' >&2
            if [[ $preview_engine == podman ]]; then
                printf 'podman --remote=false pull %s\n' "$base" >&2
            else
                printf 'docker --host %q pull %s\n' "unix://$socket" "$base" >&2
            fi
            fail 'Vorschau-Basisimage ist nicht lokal bestätigt.'
        fi
    done

    printf '%s\n' 'CraftOS: synthetische Feedback-Vorschau wird gebaut …'
    if [[ $preview_engine == podman ]]; then
        build_mounts_safe || fail 'Vorschau: Podman-Build-Standardmounts nicht bestätigt.'
    fi
    cli build "${pull_option[@]}" --network none --iidfile "$scratch/preview-image" \
        -f "$stage/infrastructure/docker/FeedbackPreview.Containerfile" "$stage" >"$scratch/preview-build.log" 2>&1 ||
        fail 'Synthetischer Vorschau-Build fehlgeschlagen.'
    if [[ $preview_engine == podman ]]; then
        build_mounts_safe || fail 'Vorschau: Podman-Build-Standardmounts nicht bestätigt.'
    fi
    preview_image=$(<"$scratch/preview-image")
    [[ $preview_image =~ ^(sha256:)?[a-f0-9]{64}$ ]] || fail 'Vorschau-Image-ID nicht bestätigt.'
    observed=$(cli image inspect --format '{{.Id}}' "$preview_image" 2>/dev/null) ||
        fail 'Vorschau-Image nicht bestätigt.'
    [[ ${observed#sha256:} == "${preview_image#sha256:}" ]] || fail 'Vorschau-Image geändert.'
    before=$(cli ps -a --no-trunc --filter "label=$label" --format '{{.ID}}' 2>/dev/null) ||
        fail 'Vorschau-Containerbestand nicht bestätigt.'
    [[ -z $before ]] || fail 'Vorschau-Run ist nicht eindeutig.'
    preview_attempted=true
    preview_container=$(cli create --pull never --name "$preview_name" --label "$label" \
        --network none --read-only --cap-drop ALL --security-opt no-new-privileges \
        --pids-limit 64 --user 1654:1654 --log-driver none "$preview_image" 2>"$scratch/preview-create.log") ||
        { preview_container=""; fail 'Synthetischer Vorschau-Container konnte nicht angelegt werden.'; }
    if [[ ! $preview_container =~ ^[a-f0-9]{64}$ ]]; then
        preview_container=""
        fail 'Vorschau-Containeridentität nicht bestätigt.'
    fi
    preview_owned "$preview_container" || fail 'Vorschau-Containeridentität nicht bestätigt.'
    isolation=$(cli inspect --format '{{.HostConfig.NetworkMode}} {{.HostConfig.ReadonlyRootfs}} {{.HostConfig.Privileged}} {{.Config.User}} {{len .Mounts}} {{len .HostConfig.PortBindings}} {{.HostConfig.PidsLimit}}' "$preview_container" 2>/dev/null) ||
        fail 'Vorschau-Isolation nicht bestätigt.'
    [[ $isolation == 'none true false 1654:1654 0 0 64' ]] || fail 'Vorschau-Isolation nicht bestätigt.'
    if [[ $preview_engine == podman ]]; then
        privileges=$(cli inspect --format '{{len .EffectiveCaps}} {{len .BoundingCaps}} {{len .HostConfig.CapAdd}} {{.HostConfig.SecurityOpt}}' "$preview_container" 2>/dev/null) ||
            fail 'Vorschau-Capabilities nicht bestätigt.'
        [[ $privileges == '0 0 0 [no-new-privileges]' ]] || fail 'Vorschau-Capabilities nicht bestätigt.'
    else
        privileges=$(cli inspect --format '{{len .HostConfig.CapDrop}} {{index .HostConfig.CapDrop 0}} {{len .HostConfig.CapAdd}} {{.HostConfig.SecurityOpt}}' "$preview_container" 2>/dev/null) ||
            fail 'Vorschau-Capabilities nicht bestätigt.'
        [[ $privileges == '1 ALL 0 [no-new-privileges]' || $privileges == '1 ALL 0 [no-new-privileges=true]' ]] ||
            fail 'Vorschau-Capabilities nicht bestätigt.'
    fi
    cli start --attach "$preview_container" >"$scratch/preview.log" 2>"$scratch/preview-error.log" ||
        fail 'Synthetische Vorschau fehlgeschlagen.'
    preview_owned "$preview_container" || fail 'Vorschau-Containeridentität geändert.'
    state=$(cli inspect --format '{{.State.Running}} {{.State.ExitCode}}' "$preview_container" 2>/dev/null) ||
        fail 'Vorschau-Status nicht bestätigt.'
    [[ $state == 'false 0' && ! -s "$scratch/preview-error.log" ]] || fail 'Vorschau nicht erfolgreich.'
    expected=(
        'Synthetische Feedback-Vorschau (kein Import)'
        'Ausgangsdatei: 2 neue Vorschau-Fakten.'
        'Folgedatei: 1 neu, 1 dateiinterne und 2 bekannte Wiederholungen.'
        'Nur Wiederholungen: 0 neue, 2 bekannte Wiederholungen.'
        'Konfliktdatei: 2 Konfliktzeilen, 0 Vorschau-Fakten.'
        'Ungültige Datei: 1 ungültige Zeile, 0 Vorschau-Fakten.'
        'Keine Daten gespeichert oder übertragen.'
    )
    [[ $(stat -c '%s' -- "$scratch/preview.log") -le 8192 ]] || fail 'Vorschau-Ausgabe nicht bestätigt.'
    mapfile -t result < "$scratch/preview.log"
    [[ ${#result[@]} == "${#expected[@]}" ]] || fail 'Vorschau-Ausgabe nicht bestätigt.'
    for index in "${!expected[@]}"; do
        [[ ${result[index]} == "${expected[index]}" ]] || fail 'Vorschau-Ausgabe nicht bestätigt.'
    done
    preview_cleanup || fail 'Vorschau-Containerbereinigung nicht bestätigt.'
    preview_attempted=false
    printf '%s\n' "${expected[@]}"
    exit 0
fi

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
        infrastructure/routing/region-proof/{SHA256SUMS,prove.sh,verify_table.cpp,covered.osm.pbf,clipped.osm.pbf,covered.addresses.json,clipped.addresses.json} \
        | cli "${build[@]}" --iidfile "$scratch/router" -f infrastructure/routing/Containerfile - \
            > "$scratch/router.log" 2>&1 || {
                # Preserve only a single exact phase marker in the bounded final
                # log window, even if cleanup removes the private build log.
                tail -c 65536 "$scratch/router.log" | awk '
                    index($0, "CraftOS-Lab-RoutingCause:") { invalid=1 }
                    index($0, "CraftOS-Routing-Failure:") {
                        count++
                        if ($0 ~ /^CraftOS-Routing-Failure: (prepare\.(setup|index|install|sources|download|verify|headers)|compile\.(extract|configure|ninja|verify))$/) marker=$2
                        else invalid=1
                    }
                    END { if (count == 1 && !invalid) print "CraftOS-Lab-RoutingCause: " marker }' >&2 || true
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
