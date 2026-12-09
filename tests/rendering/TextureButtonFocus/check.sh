#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot .NET}"
w=$(mktemp -d)
echo "TextureButton focus evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/TextureButtonFocus"
cp "$here/Probe.cs.in" "$p/TextureButtonFocus/TextureButtonFocusProbe.cs"
check_scene "$p/TextureButtonFocus.tscn" res://TextureButtonFocus/TextureButtonFocusProbe.cs TextureButtonFocus Node2D
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://TextureButtonFocus.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p/TextureButtonFocus"
check_runtime_path "$w"
export SDL_VIDEODRIVER=offscreen
for mode in plain flipped atlas only hidden; do
    NETDOT2D_TEST_FOCUS_CASE="$mode" dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/$mode.ppm" --size 320x200
done
NETDOT2D_FORCE_SPLIT_TEXTURE_TILES=1 NETDOT2D_TEST_FOCUS_CASE=flipped \
    dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/split-flipped.ppm" --size 320x200
cmp "$w/flipped.ppm" "$w/split-flipped.ppm"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels

w = Path(sys.argv[1])
black = (0, 0, 0)
face = [(255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255)]
focus = (255, 0, 255)
for mode in ("plain", "flipped", "atlas", "only", "hidden"):
    pixel = ppm_pixels(w/f"{mode}.ppm", 320, 200)
    for y in range(23, 32):
        for x in range(25, 36):
            i, j = x-26, y-24
            if not (0<=i<9 and 0<=j<7):
                want = black
            else:
                # Avoid exact pixel/texel boundary ties at the midpoint.
                if i==4 or j==3:
                    continue
                if mode == "flipped":
                    want = focus if i>4 and j>3 else face[(8-i)%4]
                elif mode != "hidden" and i<4 and j<3:
                    want = focus
                elif mode == "atlas":
                    want = face[1+(i>4)]
                elif mode == "only":
                    want = black
                else:
                    want = face[i%4]
            assert pixel(x,y)==want,(mode,x,y,pixel(x,y),want)
print("PASS tiled TextureButton focus stretches once, including atlas, focus-only and flipped paths")
PY
