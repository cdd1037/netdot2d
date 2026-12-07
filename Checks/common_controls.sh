#!/usr/bin/env bash
# Uses an existing isolated X11 display and only the text-enabled JIT profile.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY for comparison}"
w="$(mktemp -d)"
echo "Common controls evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://CommonUiMain.tscn "$w/pack"
test -s "$w/pack/fonts/OpenSans-OFL.txt"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
read -ra cf <<< "${SLIM_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
read -ra ll <<< "${SLIM_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror "${cf[@]}" "$here/Native/text.c" "${ll[@]}" -o "$w/libslim2d_text.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack" -p:Slim2DText=true
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
python3 "$here/Checks/common_controls_x11.py" "Slim2D dual-target demo" "$w/godot.log" \
    "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://CommonUiMain.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/Checks/common_controls_x11.py" "Slim2D SDL3 GPU" "$w/jit.log" \
    dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
SDL_VIDEODRIVER=offscreen dotnet "$dll" "$w/pack" "$w/jit.ppm" --size=320x200 >"$w/capture.log"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
    res://CameraVerify.tscn -- "$w/godot.png" res://CommonUiMain.tscn >"$w/official_capture.log" 2>&1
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
