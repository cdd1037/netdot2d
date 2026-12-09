#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
temp=$(mktemp -d)
trap 'rm -rf -- "$temp"' EXIT
pack="$temp/pack"
mkdir -p "$pack/shader-source"
printf '%s' '{"Nodes":[],"Scenes":{"res://Map.tscn":[{"Tiles":{"Definitions":[{}]}}]}}' >"$pack/scene.json"
cp "$here/canvas.gdshader" "$pack/shader-source/canvas.gdshader"
printf '%s' 'res://fixtures/canvas.gdshader' >"$pack/shader-source/canvas.path"
dotnet build "$root/tools/NetDot2D.Cli" -m:1 -p:UseSharedCompilation=false --artifacts-path "$temp/build"
cli="$temp/build/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet_bin=$(command -v dotnet)
# No Python executable is discoverable by the compiler.
PATH=/nonexistent "$dotnet_bin" "$cli" shaders "$pack"
python3 - "$pack" <<'PY'
import json, struct, sys
from pathlib import Path
programs = Path(sys.argv[1])/"programs"
for name in ("default","solid","radial","tiles","nine_patch","quad_batch","canvas"):
    for stage in ("vert","frag"):
        spirv = (programs/f"{name}.{stage}.spv").read_bytes()
        assert len(spirv) >= 20 and len(spirv) % 4 == 0 and struct.unpack_from("<I", spirv)[0] == 0x07230203
data = json.loads((programs/"canvas.json").read_text())
assert data["Blend"] == 1 and data["CanvasBuiltins"]
assert data["Names"] == ["gain","amount","left_edge","right_edge"]
assert data["Defaults"] == [0.25,0.025,-0.5,0.5]
assert data["VectorNames"] == ["fifth","flags","active","shift","levels","tint"]
assert data["VectorKinds"] == ["float","int","bool","vec2","vec3","color"]
assert data["VectorDefaults"] == [2,0,0,0,32768,0,0,0,1,0,0,0,0.125,0.125,0,0,0.1,0.2,0.3,0,0.5,0.6,0.7,0.8]
assert data["SamplerNames"] == ["source","screen"] and data["SamplerLinear"] == [False,True]
assert data["ScreenSampler"] == 1 and data["ScreenMipmaps"]
PY
printf 'shader_type canvas_item;\nvoid fragment() { COLOR = vec4(FRAGCOORD.xy, 0., 1.); }\n' >"$pack/shader-source/canvas.gdshader"
if PATH=/nonexistent "$dotnet_bin" "$cli" shaders "$pack" >"$temp/error" 2>&1; then
    echo 'Expected FRAGCOORD to be rejected' >&2; exit 1
fi
grep -Fx 'res://fixtures/canvas.gdshader:2: unsupported FRAGCOORD' "$temp/error"
echo 'PASS shader compiler without Python, packed uniforms, varyings, sampler metadata, tiles and diagnostics'
