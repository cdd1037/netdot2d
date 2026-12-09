#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
mkdir -p "$w/plain" "$w/tiles" "$w/custom/shader-source"
cli=(dotnet run --project "$root/tools/NetDot2D.Cli" --)
export NETDOT2D_SHADERC="$w/compiler-does-not-exist"
printf '{"Nodes":[]}\n' >"$w/plain/scene.json"
printf '{"Nodes":[],"Scenes":{"res://tiles.tscn":[{"Tiles":{"Definitions":[{}]}}]}}\n' >"$w/tiles/scene.json"
"${cli[@]}" shaders "$w/plain"
"${cli[@]}" shaders "$w/tiles"
for k in default solid radial tiles nine_patch quad_batch; do
    for extension in vert.spv frag.spv json; do
        test -s "$w/tiles/programs/$k.$extension"
        if [[ "$k" == tiles ]]; then
            test ! -e "$w/plain/programs/$k.$extension"
        else
            cmp "$w/plain/programs/$k.$extension" "$w/tiles/programs/$k.$extension"
        fi
    done
done
cp "$w/plain/scene.json" "$w/custom/"
cp "$root/samples/assets/tint.gdshader" "$w/custom/shader-source/example.gdshader"
printf 'res://tint.gdshader\n' >"$w/custom/shader-source/example.path"
if "${cli[@]}" shaders "$w/custom" >"$w/custom.log" 2>&1; then
    echo "Custom shader source unexpectedly compiled without shaderc" >&2
    exit 1
fi
grep -Fq 'Could not load shaderc from NETDOT2D_SHADERC' "$w/custom.log"
test ! -e "$w/custom/programs"
echo "PASS built-ins, optional tile programs and shaderc required only for source shaders"
