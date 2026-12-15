#!/usr/bin/env bash
# Compare the two exporters with exactly the same player and native bridge.
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET executable}"
w="$(mktemp -d)"
echo "Sample comparison evidence: $w"
case $# in
    0)
        check_build_bridge "$w/native" --embed-sdl --profile full
        bridge="$w/native/libnetdot2d.so"
        ;;
    2)
        [[ "$1" == --bridge && -f "$2" ]] || { echo 'Expected --bridge FILE' >&2; exit 2; }
        bridge="$2"
        ;;
    *) echo 'Usage: check.sh [--bridge FILE]' >&2; exit 2 ;;
esac
native="$(cd "$(dirname "$bridge")" && pwd)"
check_runtime_path "$native"
export PATH="$native:$PATH"
project="$w/GodotDemo"
check_stage "$w"
check_prepare_author "$project" "$w/import.log"
dotnet build "$root/tools/NetDot2D.Cli" -c Release -m:1 --artifacts-path "$w/tools"
cli=(dotnet "$w/tools/bin/NetDot2D.Cli/release/NetDot2D.Cli.dll")

# The verification scripts depend on Godot-only APIs. Check their exports, and
# compile one shared factory for the remaining scenes, including dynamic loads.
scenes=()
for file in "$root"/samples/scenes/*.tscn; do
    if ! grep -Fq 'res://scripts/verification/' "$file"; then
        scenes+=("res://scenes/${file##*/}")
    fi
done
"${cli[@]}" export "$root/samples" "${scenes[0]}" -o "$w/pack" --bridge "$bridge" -- "${scenes[@]:1}"
check_jit "$w" -p:NetDot2DAudio=true -p:NetDot2DText=true
player=(dotnet "$(check_jit_dll "$w")" capture)

compare_capture() {
    local probe="$1" side args=()
    local interaction=
    case "$probe" in
        scenes) args=(--probe scenes) ;;
        default) ;;
        *) interaction="$probe" ;;
    esac
    for side in source reference; do
        NETDOT2D_TEST_CAPTURE="$interaction" SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy timeout 45 "${player[@]}" \
            "$dir/$side" "$dir/$side-$probe.ppm" "${args[@]}" >"$dir/$side-$probe.log"
    done
    diff -u "$dir/source-$probe.log" "$dir/reference-$probe.log"
    cmp "$dir/source-$probe.ppm" "$dir/reference-$probe.ppm"
    # Both exports use one runner, so equality alone cannot detect a skipped interaction.
    case "$probe" in
        clicks) test "$(grep -c '^TRACE pressed ' "$dir/source-$probe.log")" -eq 2 ;;
        ui) grep -q '^UI press B' "$dir/source-$probe.log" ;;
        text) grep -q '^TEXT changed ' "$dir/source-$probe.log" ;;
    esac
    echo "PASS $name ($probe)"
}

for file in "$root"/samples/scenes/*.tscn; do
    scene="res://scenes/${file##*/}"
    name="$(basename "$file" .tscn)"
    dir="$w/$name"
    mkdir -p "$dir"
    extra=()
    if [[ "$name" == SceneTitle ]]; then
        extra=(res://scenes/{ScenePickup,SceneUnused,SceneLevel}.tscn)
    fi
    "${cli[@]}" export "$root/samples" "$scene" -o "$dir/source" --bridge "$bridge"
    check_export "$project" 45 "$scene" "$dir/reference" "${extra[@]}"
    test -s "$dir/source/scene.ndb"
    test -s "$dir/reference/scene.ndb"
    if grep -Fq 'res://scripts/verification/' "$file"; then
        echo "PASS $name (exports only)"
        continue
    fi
    for side in source reference; do "${cli[@]}" dev shaders "$dir/$side"; done
    case "$name" in
        SceneTitle|SceneLevel|TimerMain) compare_capture scenes ;;
        Mainline) compare_capture default; compare_capture clicks; compare_capture ui; compare_capture text ;;
        *) compare_capture default ;;
    esac
done
