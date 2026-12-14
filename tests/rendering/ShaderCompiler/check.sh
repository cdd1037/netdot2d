#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
temp=$(mktemp -d)
trap 'rm -rf -- "$temp"' EXIT
pack="$temp/pack"
mkdir -p "$pack/shader-source"
printf '%s' '{"Version":10,"Width":1,"Height":1,"Nodes":[],"Scenes":{"res://Map.tscn":[{"Parent":-1,"Name":"Tiles","Kind":"TileMapLayer","Fields":{},"Tiles":{"Width":16,"Height":16,"Enabled":true,"Visible":true,"Definitions":[{"Texture":"fixture"}],"Cells":[]}}]}}' >"$temp/scene-fixture.json"
cp "$here/canvas.gdshader" "$pack/shader-source/canvas.gdshader"
printf '%s' 'res://fixtures/canvas.gdshader' >"$pack/shader-source/canvas.path"
cp "$here/binding_gap.gdshader" "$pack/shader-source/binding_gap.gdshader"
printf '%s' 'res://fixtures/binding_gap.gdshader' >"$pack/shader-source/binding_gap.path"
dotnet build "$root/tools/NetDot2D.Cli" -m:1 -p:UseSharedCompilation=false --artifacts-path "$temp/build"
cli="$temp/build/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet_bin=$(command -v dotnet)
"$dotnet_bin" "$cli" dev pack encode "$temp/scene-fixture.json" "$pack/scene.ndb"
# No Python executable is discoverable by the compiler.
PATH=/nonexistent "$dotnet_bin" "$cli" dev shaders "$pack"
"$dotnet_bin" "$cli" dev pack inspect "$pack/programs/canvas.ndb" "$temp/canvas-view.json"
python3 - "$pack" "$temp/canvas-view.json" <<'PY'
import json, struct, sys
from pathlib import Path
programs = Path(sys.argv[1])/"programs"
for name in ("default","solid","radial","tiles","nine_patch","quad_batch","rounded","canvas","binding_gap"):
    for stage in ("vert","frag"):
        spirv = (programs/f"{name}.{stage}.spv").read_bytes()
        assert len(spirv) >= 20 and len(spirv) % 4 == 0 and struct.unpack_from("<I", spirv)[0] == 0x07230203
data = json.loads(Path(sys.argv[2]).read_text())
assert data["Blend"] == 1 and data["CanvasBuiltins"]
assert data["Names"] == ["gain","amount","left_edge","right_edge"]
assert data["Defaults"] == [0.25,0.025,-0.5,0.5]
assert data["VectorNames"] == ["fifth","flags","active","shift","levels","tint"]
assert data["VectorKinds"] == ["float","int","bool","vec2","vec3","color"]
assert data["VectorDefaults"] == [2,0,0,0,32768,0,0,0,1,0,0,0,0.125,0.125,0,0,0.1,0.2,0.3,0,0.5,0.6,0.7,0.8]
assert data["SamplerNames"] == ["source","screen"] and data["SamplerLinear"] == [False,True]
assert data["ScreenSampler"] == 1 and data["ScreenMipmaps"]

# SDL binds the base texture plus the three author-declared samplers in order.
# The unused middle sampler must survive, and the typed tint stays in slot zero
# of the fragment uniform block's vec4 array (byte offset 48).
fragment = (programs/"binding_gap.frag.spv").read_bytes()
words = struct.unpack(f"<{len(fragment)//4}I", fragment)
sets, bindings, pointers, variables, offsets, pos = {}, {}, {}, {}, {}, 5
while pos < len(words):
    header = words[pos]
    count, op = header >> 16, header & 65535
    assert count > 0
    args = words[pos+1:pos+count]
    if op == 71 and len(args) == 3 and args[1] in (33, 34):
        (bindings if args[1] == 33 else sets)[args[0]] = args[2]
    if op == 72 and len(args) == 4 and args[2] == 35:
        offsets[args[0], args[1]] = args[3]
    if op == 32:
        pointers[args[0]] = args[2]
    if op == 59:
        variables[args[1]] = args[0]
    pos += count
assert sorted(bindings[key] for key,value in sets.items() if value == 2) == [0, 1, 2, 3]
block, = (pointers[variables[key]] for key,value in sets.items() if value == 3 and bindings[key] == 0)
assert offsets[block, 3] == 48
PY
# Two resource names keep distinct index entries but share one compiled program.
project="$temp/project"
alias_pack="$temp/aliases"
mkdir -p "$project"
printf 'config_version=5\n' >"$project/project.godot"
printf '[gd_scene format=3]\n[node name="Root" type="Node2D"]\n' >"$project/Main.tscn"
cp "$here/binding_gap.gdshader" "$project/first.gdshader"
cp "$project/first.gdshader" "$project/second.gdshader"
"$dotnet_bin" "$cli" export "$project" res://Main.tscn -o "$alias_pack" -- \
    --shader res://first.gdshader --shader res://second.gdshader
PATH=/nonexistent "$dotnet_bin" "$cli" dev shaders "$alias_pack"
"$dotnet_bin" "$cli" dev pack inspect "$alias_pack/scene.ndb" "$temp/alias-view.json"
python3 - "$alias_pack" "$temp/alias-view.json" <<'PY_ALIAS'
import json, sys
from pathlib import Path
pack = Path(sys.argv[1])
index = json.loads(Path(sys.argv[2]).read_text())["Shaders"]
assert set(index) == {"res://first.gdshader", "res://second.gdshader"}
key, = set(index.values())
assert [f.name for f in (pack/"shader-source").glob("*.gdshader")] == [key+".gdshader"]
assert (pack/"shader-source"/(key+".path")).read_text() == "res://first.gdshader"
assert {f.name for f in (pack/"programs").glob(key+".*")} == {
    key+".ndb", key+".vert.spv", key+".frag.spv"}
PY_ALIAS
printf 'shader_type canvas_item;\nvoid fragment() { COLOR = vec4(FRAGCOORD.xy, 0., 1.); }\n' >"$pack/shader-source/canvas.gdshader"
if PATH=/nonexistent "$dotnet_bin" "$cli" dev shaders "$pack" >"$temp/error" 2>&1; then
    echo 'Expected FRAGCOORD to be rejected' >&2; exit 1
fi
grep -Fx 'res://fixtures/canvas.gdshader:2: unsupported FRAGCOORD' "$temp/error"
echo 'PASS shader compiler without Python, packed uniforms, varyings, sampler metadata, tiles, shared shader sources and diagnostics'
