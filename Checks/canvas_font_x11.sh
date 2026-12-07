#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?X11 DISPLAY for the official renderer}"
w="$(mktemp -d)"
echo "Canvas font evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
sed -i '/^\[display\]/a window/stretch/mode="canvas_items"\nwindow/stretch/aspect="keep"' "$w/GodotDemo/project.godot"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://CanvasFontMain.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
  "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
read -ra cf <<< "${SLIM_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
read -ra ll <<< "${SLIM_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror "${cf[@]}" "$here/Native/text.c" "${ll[@]}" -o "$w/libslim2d_text.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack" -p:Slim2DText=true
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
SDL_VIDEODRIVER=offscreen dotnet "$dll" "$w/pack" "$w/jit" --size=320x200,640x400,704x400,320x200 >"$w/jit.log"
SDL_VIDEODRIVER=x11 python3 "$here/Checks/canvas_input_x11.py" "$w/live.log" dotnet "$dll" "$w/pack"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
  res://CanvasFontVerify.tscn -- "$w/official" >"$w/official.log" 2>&1
python3 - "$w" <<'PY'
from PIL import Image, ImageChops
from pathlib import Path
import sys
w = Path(sys.argv[1])
def picture(path): return Image.open(w / path).convert('RGB')
one,two,wide,back = (picture(f'jit.{i}.ppm') for i in range(1,5))
assert (one.size,two.size,wide.size,back.size) == ((320,200),(640,400),(704,400),(320,200))
assert not ImageChops.difference(one,back).getbbox(), "stale fonts after returning to 1x"
assert not wide.crop((0,0,32,400)).getbbox() and not wide.crop((672,0,704,400)).getbbox(), "letterbox clipping"
assert not ImageChops.difference(wide.crop((32,0,672,400)),two).getbbox(), "letterbox must move contents without resampling"
assert [x for x in (w / 'official.log').read_text().splitlines() if x.startswith('DENSITY ')] == [
    f'DENSITY scale={scale} layout=184,116 lines=3' for scale in (1,2,1)]
rois = [tuple(x*scale for x in (12,12,196,128)) for scale in (1,2)]
for label, inputs in [('JIT',(one,two)),('Godot',(picture('official-1.png'),picture('official-2.png')))]:
    low,high = [image.crop(roi) for image,roi in zip(inputs,rois)]
    counts=sum(len({high.getpixel((x+i,y+j)) for i in (0,1) for j in (0,1)})>1
               for x in range(0,high.width,2) for y in range(0,high.height,2))
    # Nearest-upscaling a stale 1x texture would produce zero such blocks.
    assert counts>500,(label,counts)
    for glyphs in (low,high):
        rows=[y for y in range(glyphs.height) if any(glyphs.getpixel((x,y))[0]>=190 for x in range(glyphs.width))]
        assert rows and 1+sum(b-a>=3 for a,b in zip(rows,rows[1:]))==3,label
    print(f'PASS {label}: three lines at 1x and 2x; {counts} nonuniform 2x2 glyph blocks at 2x')
for i,jit in enumerate([one,two],1):
    ref=picture(f'official-{i}.png')
    a,b=jit.crop(rois[i-1]).getbbox(),ref.crop(rois[i-1]).getbbox()
    assert a and b and max(abs(x-y) for x,y in zip(a,b))<=2,(i,a,b)
print('PASS layout and glyph bounds, 1x roundtrip, 704x400 letterbox')
PY
