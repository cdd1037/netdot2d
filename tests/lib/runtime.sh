#!/usr/bin/env bash
# Shared authoring-to-JIT pipeline for focused regression fixtures.
check_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

check_stage() {
    local workspace="$1" project="${2:-$1/GodotDemo}"
    mkdir -p "$project"
    tar -C "$check_root/samples" --exclude=.godot --exclude=.netdot2d-cache --exclude=netdot2d --exclude=bin --exclude=obj \
        --exclude='*.import' --exclude='*.uid' -cf - . | tar -C "$project" -xf -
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
    # The reference exporter is injected only into disposable Godot comparison projects.
    local fixture="$check_root/tests/lib/reference-export"
    dotnet build "$check_root/src/Contract" -o "$project/../contract" -m:1 -p:UseSharedCompilation=false
    cp -r "$fixture/export" "$fixture/Directory.Build.targets" "$project/"
    cp "$check_root/tools/NetDot2D.Cli/Authoring/GameBindings.cs" "$check_root/src/SourceGenerators/PackNodeProfileSource.cs" "$project/export/"
    cp "$check_root/licenses/fonts/OpenSans-OFL.txt" "$project/assets/"
    dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
    check_import "$project" "$log"
}

check_import() {
    # Pin editor localization only for the import process. Godot 4.8 .NET
    # can crash before scanning a C# project with a localized editor.
    timeout "${3:-90}" "$GODOT" --headless --language en --path "$1" --editor --import >"$2" 2>&1
}

check_export() {
    local project="$1" seconds="$2"
    shift 2
    timeout "$seconds" "$GODOT" --headless --path "$project" res://export/Export.tscn -- "$@"
}

# JSON is a test-only representation: keep diagnostic views outside the pack.
check_pack_inspect() {
    dotnet run --project "$check_root/tools/NetDot2D.Cli" -- dev pack inspect "$@"
}

check_pack_encode() {
    dotnet run --project "$check_root/tools/NetDot2D.Cli" -- dev pack encode "$@"
}

check_compile_pack() {
    dotnet run --project "$check_root/tools/NetDot2D.Cli" -- dev shaders "$1"
}

check_build_bridge() {
    local dir="$1"
    shift
    if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
        local bridge
        bridge="$(cd "$NETDOT2D_TEST_BRIDGE_DIR" && pwd)" || return 1
        if [[ ! -f "$bridge/libnetdot2d.so" ]]; then
            echo "NETDOT2D_TEST_BRIDGE_DIR must contain libnetdot2d.so" >&2
            return 1
        fi
        mkdir -p "$dir"
        ln -s "$bridge/libnetdot2d.so" "$dir/libnetdot2d.so"
        if [[ -f "$bridge/libSDL3.so.0" ]]; then
            ln -s "$bridge/libSDL3.so.0" "$dir/libSDL3.so.0"
        fi
        return
    fi
    dotnet run --project "$check_root/tools/NetDot2D.Cli" -- dev native bridge "$dir" "$@"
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
    export LD_LIBRARY_PATH="$1${SDL_BUILD_AUDIO:+:$SDL_BUILD_AUDIO}${SDL_BUILD_SILENT:+:$SDL_BUILD_SILENT}${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
}

check_offscreen_capture() (
    local workspace="$1"
    shift
    check_runtime_path "$workspace"
    SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$workspace")" capture "$workspace/pack" "$@"
)
