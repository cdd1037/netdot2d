#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")/../../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Scroll evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
check_prepare_author "$project" "$w/import.log"
check_export "$project" 25 res://scenes/ScrollMain.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w"
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
python3 "$here/tests/ui/controls/scroll/scroll_x11.py" "NetDot2D dual-target demo" "$w/godot.log" \
    "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy res://scenes/ScrollMain.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/tests/ui/controls/scroll/scroll_x11.py" "NetDot2D SDL3 GPU" "$w/jit.log" dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
SDL_VIDEODRIVER=offscreen dotnet "$dll" capture "$w/pack" "$w/jit.ppm" --size 320x200 >"$w/capture.log"
timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy \
    res://scenes/CameraVerify.tscn -- "$w/godot.png" res://scenes/ScrollMain.tscn >"$w/capture-godot.log" 2>&1
python3 - "$w" <<'PY'
from PIL import Image,ImageChops
from pathlib import Path
import sys
w=Path(sys.argv[1])
a,b=[Image.open(w/x).convert("RGB") for x in ("jit.ppm","godot.png")]
for box in ((31,23,180,95),(32,122,208,145),(214,28,315,99),(222,122,306,180)):
    x,y=a.crop(box),b.crop(box)
    for channel in ImageChops.difference(x,y).getextrema():
        assert channel[1]<=1,box
    def coverage(img):return img.convert("L").point(lambda shade:255 if shade else 0)
    assert not ImageChops.difference(coverage(x),coverage(y)).getbbox(),box
assert a.getpixel((50,38))!=(0,0,0) and a.getpixel((230,38))==(0,0,0)
assert a.getpixel((250,140))!=(0,0,0) and a.getpixel((235,140))==(0,0,0)
print("PASS wheel, Shift+wheel, focus reveal, Enter, scrollbar drag and visibility clipping match")
PY
