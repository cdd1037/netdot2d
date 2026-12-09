#!/usr/bin/env bash
# Uses an existing isolated X11 display and only the text-enabled JIT profile.
set -euo pipefail
here="$(cd "$(dirname "$0")/../../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY for comparison}"
w="$(mktemp -d)"
echo "Common controls evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
check_prepare_author "$project" "$w/import.log"
check_export "$project" 25 res://scenes/CommonUiMain.tscn "$w/pack"
test -s "$w/pack/fonts/OpenSans-OFL.txt"
check_compile_pack "$w/pack"
check_build_bridge "$w" text
check_jit "$w" -p:NetDot2DText=true
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
python3 "$here/tests/ui/controls/common_controls/common_controls_x11.py" "NetDot2D dual-target demo" "$w/godot.log" \
    "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy res://scenes/CommonUiMain.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/tests/ui/controls/common_controls/common_controls_x11.py" "NetDot2D SDL3 GPU" "$w/jit.log" \
    dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
SDL_VIDEODRIVER=offscreen dotnet "$dll" capture "$w/pack" "$w/jit.ppm" --size 320x200 >"$w/capture.log"
timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy \
    res://scenes/CameraVerify.tscn -- "$w/godot.png" res://scenes/CommonUiMain.tscn >"$w/official_capture.log" 2>&1
python3 - "$w" <<'PY'
from PIL import Image,ImageChops
from pathlib import Path
import sys
w=Path(sys.argv[1])
a,b=[Image.open(w/x).convert("RGB") for x in ("jit.ppm","godot.png")]
assert a.size==b.size==(320,200)
for box in [(15,13,74,57),(101,27,117,43),(15,61,74,71)]:
    x,y=a.crop(box),b.crop(box)
    assert x.getbbox() and ImageChops.difference(x,y).getbbox() is None,box
for box in [(18,92,62,113),(180,91,233,114),(188,34,240,58),(66,173,97,190)]:
    # Button glyph and percentage masks have individually visible bright pixels.
    assert sum(max(px)>140 for px in a.crop(box).getdata())>6,box
trace=(w/"jit.trace").read_text().splitlines()
assert len(trace)==26,trace
print("PASS 26 Godot/JIT layout and signal trace lines; ColorRect/TextureRect/Panel match; button captions and percentage draw")
PY
