#!/usr/bin/env bash
# Opt-in publish check. --run is offscreen, --live also opens native windows.
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
case "${1:-}" in
    vulkan) rid=linux-x64; ext=spv; driver=vulkan ;;
    d3d12) rid=win-x64; ext=dxil; driver=direct3d12 ;;
    metal) rid=osx-arm64; ext=msl; driver=metal ;;
    *) echo "Usage: $0 vulkan|d3d12|metal [--run|--live]" >&2; exit 2 ;;
esac
backend=$1
case "${2:-}" in ''|--run|--live) ;; *) exit 2 ;; esac
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
# Make the dependency matrix part of the test, not merely documentation.
if [[ "$backend" != d3d12 ]]; then export NETDOT2D_DXC="$w/must-not-use-dxc"; fi
if [[ "$backend" == vulkan ]]; then export NETDOT2D_SPIRV_CROSS="$w/must-not-use-spirv-cross"; fi
mkdir "$w/game"
proj="$w/game/Game.csproj"
if [[ -n "${NETDOT2D_TEST_PACKAGE_VERSION:-}" ]]; then
    engine='<PackageReference Include="NetDot2D" Version="'$NETDOT2D_TEST_PACKAGE_VERSION'" />'
    include="<ItemGroup>$engine</ItemGroup>"
else
    include="<Import Project=\"$root/src/NetDot2D.Game.props\" />"
fi
cat >"$proj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  $include
</Project>
PROJECT
cat >"$w/game/project.godot" <<'PROJECT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=64
window/size/viewport_height=64
PROJECT
cp "$root/tests/workflow/PublishBackends/LiveProbe.cs" "$w/game/"
cat >"$w/game/Main.tscn" <<'SCENE'
[gd_scene load_steps=7 format=3]
[ext_resource type="Shader" path="res://effect.gdshader" id="1"]
[ext_resource type="Texture2D" path="res://left.png" id="2"]
[ext_resource type="Texture2D" path="res://right.png" id="3"]
[ext_resource type="Script" path="res://LiveProbe.cs" id="4"]
[sub_resource type="ShaderMaterial" id="ShaderMaterial_1"]
shader = ExtResource("1")
shader_parameter/first = ExtResource("2")
shader_parameter/last = ExtResource("3")
shader_parameter/gain = Vector3(0.5, 0.25, 1)
[node name="Root" type="Control"]
script = ExtResource("4")
[node name="Effect" type="ColorRect" parent="."]
offset_right = 64.0
offset_bottom = 64.0
material = SubResource("ShaderMaterial_1")
[node name="Clip" type="Control" parent="."]
offset_left = 24.0
offset_top = 24.0
offset_right = 40.0
offset_bottom = 40.0
clip_contents = true
[node name="Red" type="ColorRect" parent="Clip"]
offset_left = -6.0
offset_top = -6.0
offset_right = 22.0
offset_bottom = 22.0
color = Color(1, 0, 0, 1)
SCENE
cat >"$w/game/effect.gdshader" <<'SHADER'
shader_type canvas_item;
uniform sampler2D first : filter_nearest;
uniform sampler2D unused_middle : filter_nearest;
uniform sampler2D last : filter_nearest;
uniform vec3 gain = vec3(1.0);
void fragment() {
    COLOR = vec4((texture(first, UV).rgb + texture(last, UV).rgb * 0.5) * gain, 1.0);
}
SHADER
python3 - "$w/game" <<'PY'
import struct, sys, zlib
from pathlib import Path

def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

def png(name, pixels):
    Path(sys.argv[1], name + ".png").write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", 2, 1, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(bytes((0, *pixels))))
        + chunk(b"IEND", b""))

png("left", (255, 0, 0, 0, 255, 0))
png("right", (0, 255, 0, 0, 0, 255))
PY
props=(-r "$rid" --self-contained false -p:UseAppHost=false -m:1 -p:UseSharedCompilation=false "-p:NetDot2DPublishBackend=$backend")
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR"); fi
if [[ -n "${NETDOT2D_TEST_PACKAGE_FEED:-}" ]]; then props+=("-p:RestoreAdditionalProjectSources=$NETDOT2D_TEST_PACKAGE_FEED"); fi
dotnet publish "$proj" "${props[@]}" -o "$w/sidecar"
python3 - "$w/sidecar/pack.ndpack" "$ext" <<'PY'
import struct, sys
from pathlib import Path
path, ext = sys.argv[1:]
blob = Path(path).read_bytes()
magic, version, count, index = struct.unpack_from("<IIIQ", blob)
assert magic == 0x4b50444e and version == 1
shaders = {}
for _ in range(count):
    length, offset, size = struct.unpack_from("<IQQ", blob, index)
    index += 20
    name = blob[index:index+length].decode()
    index += length
    assert not name.startswith("shader-source/")
    if name.startswith("programs/") and not name.endswith(".ndb"):
        shaders[name] = blob[offset:offset+size]
assert len(shaders) >= 16 and len(shaders) % 2 == 0
for name, code in shaders.items():
    assert name.endswith("." + ext), name
    peer = name.replace(".vert.", ".frag.") if ".vert." in name else name.replace(".frag.", ".vert.")
    assert peer != name and peer in shaders
    if ext == "dxil":
        assert code.startswith(b"DXBC") and b"DXIL" in code, name
    elif ext == "msl":
        entry = b"nd_vertex(" if ".vert." in name else b"nd_fragment("
        assert code.endswith(b"\0") and entry in code, name
    else:
        assert code.startswith(b"\x03\x02\x23\x07"), name
PY
for tool in spirv-cross spirv-cross.exe dxc dxc.exe dxcompiler.dll libdxcompiler.so; do
    test ! -e "$w/sidecar/$tool"
done
dotnet publish "$proj" "${props[@]}" --no-restore -p:NetDot2DEmbedPack=true -o "$w/embedded"
test ! -e "$w/embedded/pack.ndpack"
if [[ "$backend" != vulkan ]]; then
    if dotnet publish "$proj" "${props[@]}" --no-build -o "$w/no-build" >"$w/no-build.log" 2>&1; then
        echo "Unexpectedly published alternate backend without building" >&2
        exit 1
    fi
    grep -F 'Remove --no-build' "$w/no-build.log"
fi
if [[ "${2:-}" == --run || "${2:-}" == --live ]]; then
    # On Linux an offscreen SDL driver is appropriate; on Windows and macOS
    # use the normal OS video driver to create the D3D12/Metal device.
    if [[ "$backend" == vulkan ]]; then capture_env=(env SDL_VIDEODRIVER=offscreen); else capture_env=(env); fi
    "${capture_env[@]}" dotnet "$w/sidecar/Game.dll" capture "$w/sidecar/pack.ndpack" "$w/sidecar.ppm" | tr -d '\r' | tee "$w/run.log"
    grep -Fx "GPU $driver" "$w/run.log"
    "${capture_env[@]}" dotnet "$w/embedded/Game.dll" capture - "$w/embedded.ppm"
    cmp "$w/sidecar.ppm" "$w/embedded.ppm"
    python3 - "$w/sidecar.ppm" <<'PY'
import sys
from pathlib import Path
magic, dimensions, maximum, image = Path(sys.argv[1]).read_bytes().split(b"\n", 3)
assert (magic, dimensions, maximum, len(image)) == (b"P6", b"64 64", b"255", 64 * 64 * 3)
for (x, y), expected in {
    (10, 10): (128, 32, 0), (52, 10): (0, 64, 128),
    (20, 32): (128, 32, 0), (44, 32): (0, 64, 128),
    (26, 32): (255, 0, 0), (38, 32): (255, 0, 0),
}.items():
    i = (y * 64 + x) * 3
    actual = tuple(image[i:i+3])
    assert all(abs(a-b) <= 1 for a,b in zip(actual,expected)), ((x,y),actual,expected)
PY
    echo "PASS $backend offscreen: two textures, custom uniform, rectangular clip"
fi
if [[ "${2:-}" == --live ]]; then
    # Run in a desktop session and bound the wait externally in case the GPU hangs.
    case "${SDL_VIDEODRIVER:-}" in offscreen|dummy) echo "--live requires a desktop video driver" >&2; exit 2 ;; esac
    NETDOT2D_BACKEND_LIVE_PROBE=1 python3 - "$w/sidecar/Game.dll" "$driver" <<'PY'
import subprocess, sys
result = subprocess.run(["dotnet", sys.argv[1]], stdout=subprocess.PIPE,
                        stderr=subprocess.STDOUT, text=True, timeout=45)
print(result.stdout, end="")
result.check_returncode()
lines = result.stdout.splitlines()
assert f"GPU {sys.argv[2]}" in lines
assert "PASS live native windows" in lines
PY
fi
echo "PASS $backend publish: target shaders, sidecar, embedded pack, no compiler in player"
