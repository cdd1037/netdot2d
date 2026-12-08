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
    python3 "$check_root/tools/shaders/compile.py" "$1"
}

check_build_bridge() {
    local dir="$1" text=OFF audio=OFF jpeg=OFF webp=OFF
    shift
    for kind in "$@"; do
        case "$kind" in
            text) text=ON ;;
            audio) audio=ON ;;
            jpeg) jpeg=ON ;;
            webp) webp=ON ;;
            *) echo "Unknown bridge feature: $kind" >&2; return 2 ;;
        esac
    done
    mkdir -p "$dir"
    NETDOT2D_TEXT="$text" NETDOT2D_AUDIO="$audio" NETDOT2D_JPEG="$jpeg" NETDOT2D_WEBP="$webp" \
        "$check_root/tools/native/build-native-bridge.sh" "$dir/libnetdot2d.so" "$SDL_BUILD_AUDIO"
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
