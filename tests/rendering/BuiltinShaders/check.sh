#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
mkdir -p "$w/plain" "$w/tiles" "$w/custom/shader-source"
cli=(dotnet run --project "$root/tools/NetDot2D.Cli" --)
export NETDOT2D_SHADERC="$w/compiler-does-not-exist"
printf '{"Version":8,"Width":1,"Height":1,"Nodes":[]}\n' >"$w/plain-fixture.json"
printf '{"Version":8,"Width":1,"Height":1,"Nodes":[],"Scenes":{"res://tiles.tscn":[{"Parent":-1,"Name":"Tiles","Kind":"TileMapLayer","Fields":{},"Tiles":{"Width":16,"Height":16,"Enabled":true,"Visible":true,"Definitions":[{"Texture":"fixture"}],"Cells":[]}}]}}\n' >"$w/tiles-fixture.json"
for name in plain tiles; do
    "${cli[@]}" dev pack encode "$w/$name-fixture.json" "$w/$name/scene.ndb"
done
"${cli[@]}" dev shaders "$w/plain"
"${cli[@]}" dev shaders "$w/tiles"
for k in default solid radial tiles nine_patch quad_batch rounded rounded_mask; do
    for extension in vert.spv frag.spv ndb; do
        test -s "$w/tiles/programs/$k.$extension"
        if [[ "$k" == tiles ]]; then
            test ! -e "$w/plain/programs/$k.$extension"
        else
            cmp "$w/plain/programs/$k.$extension" "$w/tiles/programs/$k.$extension"
        fi
    done
done
cp "$w/plain/scene.ndb" "$w/custom/"
cp "$root/samples/assets/tint.gdshader" "$w/custom/shader-source/example.gdshader"
printf 'res://tint.gdshader\n' >"$w/custom/shader-source/example.path"
if "${cli[@]}" dev shaders "$w/custom" >"$w/custom.log" 2>&1; then
    echo "Custom shader source unexpectedly compiled without shaderc" >&2
    exit 1
fi
grep -Fq 'Could not load shaderc from NETDOT2D_SHADERC' "$w/custom.log"
test ! -e "$w/custom/programs"
echo "PASS built-ins, optional tile programs and shaderc required only for source shaders"
