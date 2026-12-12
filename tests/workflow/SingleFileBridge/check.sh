#!/usr/bin/env bash
set -euo pipefail
if [[ "$(uname -s):$(uname -m)" != Linux:x86_64 ]]; then
    echo 'SingleFileBridge requires a Linux x64 host.' >&2
    exit 2
fi
root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
mkdir "$w/game"
printf 'config_version=5\n[application]\nrun/main_scene="res://Main.tscn"\n' >"$w/game/project.godot"
printf '[gd_scene format=3]\n[node name="Main" type="Node2D"]\n' >"$w/game/Main.tscn"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"

publish() {
    local output="$1"; shift
    dotnet "$cli" dev publish --project "$w/game" -o "$output" -- -p:PublishSingleFile=true "$@"
    test -s "$output/Game"
    test ! -e "$output/Game.dll"
    test -s "$output/pack.ndpack"
    test ! -e "$output/pack"
}

publish "$w/loose" -p:PublishSelfContained=false
test -s "$w/loose/libnetdot2d.so"

for standalone in false true; do
    out="$w/bundled-$standalone"
    extract="$w/extract-$standalone"
    publish "$out" "-p:PublishSelfContained=$standalone" -p:IncludeNativeLibrariesForSelfExtract=true
    test ! -e "$out/libnetdot2d.so"
    DOTNET_BUNDLE_EXTRACT_BASE_DIR="$extract" SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy \
        "$out/Game" capture "$out/pack.ndpack" "$w/frame-$standalone.ppm" | grep -F 'GPU vulkan'
    test -s "$w/frame-$standalone.ppm"
    test -n "$(find "$extract" -name libnetdot2d.so -type f -size +0c -print -quit)"
    test -z "$(find "$extract" -name pack.ndpack -print -quit)"
done
echo 'PASS .NET bundles and loads the native bridge only on request; the game pack remains beside the app'
