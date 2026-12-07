#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Scroll evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://ScrollMain.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack"
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
python3 "$here/Checks/scroll_x11.py" "Slim2D dual-target demo" "$w/godot.log" \
    "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://ScrollMain.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/Checks/scroll_x11.py" "Slim2D SDL3 GPU" "$w/jit.log" dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
SDL_VIDEODRIVER=offscreen dotnet "$dll" "$w/pack" "$w/jit.ppm" --size=320x200 >"$w/capture.log"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
    res://CameraVerify.tscn -- "$w/godot.png" res://ScrollMain.tscn >"$w/capture-godot.log" 2>&1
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
