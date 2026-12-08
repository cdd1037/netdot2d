#!/usr/bin/env bash
# Shared authoring-to-JIT pipeline for focused regression fixtures.
check_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"

check_stage() {
    local workspace="$1" project="${2:-$1/GodotDemo}"
    python3 "$check_root/Tools/sync.py" "$check_root/GodotDemo" "$project"
    python3 "$check_root/Tools/sync.py" "$check_root/Contract" "$workspace/Contract"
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

check_san9_font() {
    local source="$1" font="$2" project="$3"
    cp "$source/assets/"{GameFont.tres,LXGWWenKaiMonoGBLite-Medium.ttf.import} "$project/assets/"
    cp "$font" "$project/assets/LXGWWenKaiMonoGBLite-Medium.ttf"
    # The source still has its own authoritative custom-font setting.
    local setting
    setting="$(grep '^theme/custom_font=' "$source/project.godot")"
    printf '\n[gui]\n%s\n' "$setting" >>"$project/project.godot"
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
    timeout "$seconds" "$GODOT" --headless --path "$project" res://Export.tscn -- "$@"
}

check_compile_pack() {
    python3 "$check_root/Tools/compile.py" "$1"
}

check_build_gpu() {
    "${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
        "$check_root/Native/gpu.c" -lSDL3 -o "$1"
}

check_build_audio() {
    "${CC:-cc}" -shared -fPIC -O2 -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
        "$check_root/Native/audio.c" -lSDL3 -o "$1"
}

check_build_text() {
    local -a cflags libs
    read -r -a cflags <<< "${NETDOT2D_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
    read -r -a libs <<< "${NETDOT2D_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
    "${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror "${cflags[@]}" "$check_root/Native/text.c" "${libs[@]}" -o "$1"
}

check_jit() {
    local workspace="$1"
    shift
    dotnet build "$check_root/Runner" -c Release --artifacts-path "$workspace/build" -m:1 \
        -p:UseSharedCompilation=false -p:NetDot2DPack="$workspace/pack" "$@"
}

check_jit_dll() {
    printf '%s/build/bin/NetDot2D.Runtime/release/NetDot2D.Runtime.dll\n' "$1"
}

check_runtime_path() {
    export LD_LIBRARY_PATH="$1:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
}
