#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
p="$w/project"
mkdir -p "$p"
cat >"$p/project.godot" <<'PROJECT'
config_version=5
[display]
window/size/viewport_width=96
window/size/viewport_height=64
window/stretch/mode="canvas_items"
window/stretch/aspect="keep"
window/stretch/scale_mode="integer"
[rendering]
environment/defaults/default_clear_color=Color(0, 0, 1, 1)
PROJECT
cat >"$p/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[node name="Root" type="Node2D"]
[node name="Mark" type="ColorRect" parent="."]
offset_left = 12.0
offset_top = 28.0
offset_right = 13.0
offset_bottom = 29.0
color = Color(1, 0, 0, 1)
SCENE
check_build_bridge "$w"
export LD_LIBRARY_PATH="$w${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet build "$root/tools/NetDot2D.Cli" -c Release -m:1 -p:UseSharedCompilation=false
cli="$root/tools/NetDot2D.Cli/bin/Release/net10.0/NetDot2D.Cli.dll"
dotnet "$cli" export \
    "$p" res://Entry.tscn -o "$w/pack" --bridge "$w/libnetdot2d.so"
dotnet "$cli" dev shaders "$w/pack"
check_jit "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame" --size 265x175,80x48
PYTHONPATH="$root/tests/lib" PYTHONDONTWRITEBYTECODE=1 python3 - "$w" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels
w = Path(sys.argv[1])
red, blue, black = (255,0,0), (0,0,255), (0,0,0)
large = ppm_pixels(w/'frame.1.ppm',265,175)
small = ppm_pixels(w/'frame.2.ppm',80,48)
for x,y in ((0,0),(36,24),(229,24),(70,23),(70,152)):
    assert large(x,y)==black,(x,y,large(x,y))
for x,y in ((37,24),(228,151),(60,80),(63,80),(61,79),(61,82)):
    assert large(x,y)==blue,(x,y,large(x,y))
for x,y in ((61,80),(61,81),(62,80),(62,81)):
    assert large(x,y)==red,(x,y,large(x,y))
assert small(12,28)==red and small(79,47)==blue
PY
echo 'PASS integer CanvasItems uses black letterboxing, exact 2x pixels and top-left 1x undersize crop'
