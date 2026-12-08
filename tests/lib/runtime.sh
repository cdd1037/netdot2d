#!/usr/bin/env bash
# Shared authoring-to-JIT pipeline for focused regression fixtures.
check_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

check_stage() {
    local workspace="$1" project="${2:-$1/GodotDemo}"
    "$check_root/tools/build/stage-sample.sh" "$workspace" "$project"
}

check_scene() {
    local file="$1" script="$2" name="$3" kind="$4"
    cat >"$file" <<EOF
[gd_scene format=3]
[ext_resource type="Script" path="$script" id="1"]
[node name="$name" type="$kind"]
script=ExtResource("1")
EOF
}

check_prepare_author() {
    local project="$1" log="$2"
    dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
    check_import "$project" "$log"
}

check_import() {
    timeout 90 "$GODOT" --headless --path "$1" --editor --import >"$2" 2>&1
}

check_export() {
    local project="$1" seconds="$2"
    shift 2
    timeout "$seconds" "$GODOT" --headless --path "$project" res://export/Export.tscn -- "$@"
}

check_compile_pack() {
    dotnet run --project "$check_root/tools/NetDot2D.Cli" -- shaders "$1"
}

check_build_bridge() {
    local dir="$1"
    shift
    local features=("$@")
    local option
    for option in mp3 svg; do
        local switch="NETDOT2D_${option^^}"
        if [[ "${!switch:-OFF}" == ON ]]; then features+=("$option"); fi
    done
    NETDOT2D_NATIVE_DEPS="${NETDOT2D_NATIVE_DEPS:-system}" dotnet run \
        --project "$check_root/tools/NetDot2D.Cli" -- native bridge "$SDL_BUILD_AUDIO" "$dir" "${features[@]}"
}

check_jit() {
    local workspace="$1"
    shift
    dotnet build "$check_root/src/Runtime" -c Release --artifacts-path "$workspace/build" -m:1 \
        -p:UseSharedCompilation=false -p:NetDot2DPack="$workspace/pack" "$@"
}

check_jit_dll() {
    printf '%s/build/bin/NetDot2D.Runtime/release/NetDot2D.Runtime.dll\n' "$1"
}

check_runtime_path() {
    export LD_LIBRARY_PATH="$1:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
}
