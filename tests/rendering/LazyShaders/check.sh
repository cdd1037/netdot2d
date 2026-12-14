#!/usr/bin/env bash
# Opt-in offscreen regression for resource loading versus drawing.
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
mkdir "$w/game"
check_build_bridge "$w/native" --embed-sdl --profile full
cat >"$w/game/Game.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$w/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
PROJECT
cat >"$w/game/project.godot" <<'PROJECT'
config_version=5
[application]
config/name="Lazy shader test"
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=64
window/size/viewport_height=64
PROJECT
echo '{"shaders":["res://effect.gdshader"]}' >"$w/game/netdot2d.json"
check_scene "$w/game/Main.tscn" res://Probe.cs Root Control
cat >"$w/game/effect.gdshader" <<'SHADER'
shader_type canvas_item;
uniform float gain = 0.5;
void fragment() { COLOR = vec4(0.0, gain, 0.0, 1.0); }
SHADER
cat >"$w/game/Probe.cs" <<'CS'
using Godot;
public partial class Probe : Control
{
    private ViewportTexture? _mirror;
    public override void _Draw()
    {
        if(_mirror is not null)DrawTexture(_mirror,new(32,0));
    }
    public override void _Ready()
    {
        var shader = ResourceLoader.Load<Shader>("res://effect.gdshader") ?? throw new Exception("no shader");
        var material = new ShaderMaterial { Shader = shader };
        if (material.GetShaderParameter("gain").AsDouble() != 0.5)
            throw new Exception("shader default uniform did not load");
        // A visible layout-only Control has no rectangles to submit.
        Material = material;
        Console.WriteLine("PASS shader metadata loaded");
        if (Environment.GetEnvironmentVariable("NETDOT2D_LAZY_TEST_VIEWPORT") is {} mode)
        {
            var view=new SubViewport{Size=new(12,12),RenderTargetUpdateMode=mode=="ready"
                ?SubViewport.UpdateMode.Always:SubViewport.UpdateMode.Disabled};
            view.AddChild(new ColorRect{Size=new(12,12),Color=Colors.White});
            AddChild(view);
            _mirror=view.GetTexture();
            AddChild(new Sprite2D{Centered=false,Texture=_mirror,Material=material});
            AddChild(new TextureRect{Position=new(16,0),Size=new(12,12),Texture=_mirror,Material=material});
        }
        if (Environment.GetEnvironmentVariable("NETDOT2D_LAZY_TEST_DRAW") == "1")
            AddChild(new ColorRect { Size = new(64, 64), Material = material });
    }
}
CS
dotnet build "$w/game/Game.csproj" -m:1 -p:UseSharedCompilation=false
out="$w/game/bin/Debug/net10.0"
python3 - "$out/pack.ndpack" "$w/no-stages" <<'PY'
import struct, sys
from pathlib import Path
blob = Path(sys.argv[1]).read_bytes()
magic, version, count, index = struct.unpack_from("<IIIQ", blob)
assert (magic, version) == (0x4b50444e, 1)
dest = Path(sys.argv[2])
for _ in range(count):
    length, offset, size = struct.unpack_from("<IQQ", blob, index)
    index += 20
    name = blob[index:index + length].decode()
    index += length
    if name != "scene.ndb" and not (name.startswith("programs/") and name.endswith(".ndb")):
        continue
    target = dest / name
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_bytes(blob[offset:offset + size])
PY

export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
check_runtime_path "$w/native"
dotnet "$out/Game.dll" capture "$w/no-stages" "$w/unused.ppm" | tee "$w/load.log"
grep -Fxq 'PASS shader metadata loaded' "$w/load.log"
NETDOT2D_LAZY_TEST_VIEWPORT=empty dotnet "$out/Game.dll" capture "$w/no-stages" "$w/viewport-empty.ppm"
NETDOT2D_LAZY_TEST_VIEWPORT=ready dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/viewport-ready.ppm"
NETDOT2D_LAZY_TEST_DRAW=1 dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/used.ppm"
if NETDOT2D_LAZY_TEST_DRAW=1 dotnet "$out/Game.dll" capture "$w/no-stages" "$w/missing.ppm" >"$w/missing.log" 2>&1; then
    echo "Drawing unexpectedly succeeded without shader stages" >&2
    exit 1
fi
grep -Fxq 'PASS shader metadata loaded' "$w/missing.log"
grep -Eiq 'programs/.*\.vert\.spv' "$w/missing.log"
# A bytecode file being present does not bypass stage validation.
custom=$(find "$w/no-stages/programs" -maxdepth 1 -name '*.ndb' -printf '%f\n' | grep -E '^[a-f0-9]{64}\.ndb$')
printf invalid >"$w/no-stages/programs/${custom%.ndb}.vert.spv"
if NETDOT2D_LAZY_TEST_DRAW=1 dotnet "$out/Game.dll" capture "$w/no-stages" "$w/invalid.ppm" >"$w/invalid.log" 2>&1; then
    echo "Drawing unexpectedly succeeded with invalid shader bytecode" >&2
    exit 1
fi
grep -Fq 'invalid Vulkan shader:' "$w/invalid.log"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
w = Path(sys.argv[1])
u = ppm_pixels(w/"unused.ppm",64,64)(32,32)
d = ppm_pixels(w/"used.ppm",64,64)(32,32)
assert u == (0,0,0),u
assert d in ((0,127,0),(0,128,0)),d
empty = ppm_pixels(w/"viewport-empty.ppm",64,64)
ready = ppm_pixels(w/"viewport-ready.ppm",64,64)
for x in (5,21,37):
    assert empty(x,5) == (0,0,0),empty(x,5)
    assert ready(x,5) in ((0,127,0),(0,128,0)),ready(x,5)
PY
echo "PASS unused shaders need only metadata, drawn shaders validate stages and render correctly"
