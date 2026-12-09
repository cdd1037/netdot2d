#!/usr/bin/env bash
# Tree rows share the renderer's native scissor with ancestor clips and scrollbars.
set -euo pipefail
case_dir="$(cd "$(dirname "$0")" && pwd)"
here="$(cd "$case_dir/../../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
w="$(mktemp -d)"
echo "Tree clip frame: $w"
p="$w/project/TreeClip"; mkdir -p "$p"
printf 'config_version=5\n[display]\nwindow/size/viewport_width=320\nwindow/size/viewport_height=200\n' >"$w/project/project.godot"
cp "$case_dir/TreeClipProbe.cs.in" "$p/TreeClipProbe.cs"
check_scene "$w/project/TreeClipProbe.tscn" "res://TreeClip/TreeClipProbe.cs" "TreeClip" "Control"
dotnet run --project "$here/tools/NetDot2D.Cli" -- export "$w/project" res://TreeClipProbe.tscn -o "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p"
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/capture.ppm" --size 320x200 >"$w/jit.log" 2>&1
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$here/tests/lib" python3 - "$w" <<'PY_CHECK'
from pathlib import Path
from pixels import ppm_pixels
import re,sys
w=Path(sys.argv[1])
trace=(w/"jit.log").read_text()
match=re.search(r"TREE_CLIP_HEADER=(\d+) TREE_CLIP_SCROLL_TOP=(\d+)",trace)
header=int(match[1])+12
scroll_top=int(match[2])
assert header < scroll_top < 100,"scrollbar should be inside the clipped tree"
pixel=ppm_pixels(w/"capture.ppm",320,200)
red,green=(255,0,0),(0,255,0)
assert pixel(15,header-1)!=red,"top row must not bleed into header"
assert pixel(15,header)==red,"top row must be drawn directly under header"
assert pixel(95,header)==red and pixel(96,header)!=red,"ancestor clips translated body"
assert pixel(15,scroll_top-1)==red and pixel(15,scroll_top)!=red,"row must not bleed into horizontal scrollbar"
assert pixel(7,108)==green,"clip must not leak into another canvas item"
print("PASS Tree partial first row, header/scrollbar clips and inherited clip")
PY_CHECK
