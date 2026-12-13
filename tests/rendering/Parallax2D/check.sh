#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
source "$here/../../lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
cp "$here"/{Main.tscn,Probe.cs} "$w/"
cat >"$w/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=80
window/size/viewport_height=60
GODOT
check_build_bridge "$w/native" --embed-sdl --profile full
cat >"$w/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$w/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$check_root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false
check_runtime_path "$w/native"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
out="$w/bin/Debug/net10.0"
for mode in east west long manual finite zoom; do
    PARALLAX_TEST=$mode dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/$mode.ppm" --size 80x60
done
NETDOT2D_FORCE_UNCULLED_SPRITES=1 PARALLAX_TEST=west dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/unculled.ppm" --size 80x60
cmp "$w/west.ppm" "$w/unculled.ppm"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$check_root/tests/lib" python3 - "$w" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
w = Path(sys.argv[1])
red, blue, black = (255,0,0), (0,0,255), (0,0,0)
for mode, (x_phase, y_phase) in {
    "east": (3-50*.5, 2+20*.25),
    "west": (3+246*.5, 2-232*.25),
    "long": (3-67108864*.5, 2-67108864*.25),
    "zoom": (3-4*.5, 2+8*.25),
}.items():
    p = ppm_pixels(w/f"{mode}.ppm",80,60)
    scale = 2 if mode == "zoom" else 1
    for y in range(60):
        for x in range(80):
            expect = blue if (x//scale-x_phase)%16 < 5 and (y//scale-y_phase)%12 < 4 else red
            assert p(x,y)==expect, (mode,x,y,p(x,y),expect)
p = ppm_pixels(w/"manual.ppm",80,60)
for y in range(60):
    for x in range(80):
        expect = black if not 14 <= y < 26 else blue if y < 18 and (x+5)%16 < 5 else red
        assert p(x,y)==expect, ("manual",x,y,p(x,y),expect)
p = ppm_pixels(w/"finite.ppm",80,60)
assert p(6,2)==blue and p(6,14)==blue and p(6,26)==black
assert p(22,2)==black
print("PASS authored and scripted Parallax2D, signed camera scroll and zoom, seamless repeats, single axis and bounded count")
PY
