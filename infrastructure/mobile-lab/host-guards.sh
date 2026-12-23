# Sourced by the launcher (and isolated source tests), not an entry point.
owned() {
  local kind=$1 name=$2 format
  if [[ $kind == container ]]; then format='{{index .Config.Labels "io.craftos.mobile-lab.run"}}'; else format='{{index .Labels "io.craftos.mobile-lab.run"}}'; fi
  [[ $( "${cli[@]}" "$kind" inspect --format "$format" "$name" 2>/dev/null) == "$run" ]]
}
unused() {
  ! "${cli[@]}" "$1" inspect "$2" >/dev/null 2>&1
}
remove_owned() {
  local kind=$1 name=$2 created=$3
  [[ $created == yes ]] || return 0
  owned "$kind" "$name" || return 0
  if [[ $kind == container ]]; then "${cli[@]}" rm -f "$name" >/dev/null; else "${cli[@]}" "$kind" rm "$name" >/dev/null; fi
}
# No intermediate symlink or explicit source symlink. Relative regular files only.
validate_source() {
  local path=$1 component prefix= rest=$1
  [[ $path != /* && -n $path ]] || return 1
  while [[ $rest == */* ]]; do
    component=${rest%%/*}
    [[ -n $component && $component != . && $component != .. ]] || return 1
    prefix+="$component/"
    [[ -d ${prefix%/} && ! -L ${prefix%/} ]] || return 1
    rest=${rest#*/}
  done
  [[ -n $rest && $rest != . && $rest != .. && -f $path && ! -L $path ]]
}
# A private configuration and empty auth file, never host registry tokens,
# Docker contexts/builders, proxy values or container-client config overrides.
make_profile() {
  mkdir "$scratch/docker" "$scratch/config"
  printf '{"auths":{}}\n' > "$scratch/docker/config.json"
  printf '{"auths":{}}\n' > "$scratch/auth.json"
  profile=(env -i "PATH=$PATH" "HOME=$HOME" "XDG_RUNTIME_DIR=/run/user/$EUID"
           "XDG_CONFIG_HOME=$scratch/config" "DOCKER_CONFIG=$scratch/docker"
           "REGISTRY_AUTH_FILE=$scratch/auth.json")
}
