#!/usr/bin/env bash
# One JIT build and one official X11 render. Run with an available X11 DISPLAY.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?X11 DISPLAY for the official renderer}"
w="$(mktemp -d)"
echo "Camera evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://CameraMain.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
  "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack"
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  dotnet "$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll" "$w/pack" "$w/jit.ppm" >"$w/jit.log"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
  res://CameraVerify.tscn -- "$w/official.png" >"$w/official.log" 2>&1
diff -u <(grep '^CAM ' "$w/official.log") <(grep '^CAM ' "$w/jit.log")
python3 - "$w" <<'PY'
from PIL import Image, ImageChops
from pathlib import Path
import sys
w = Path(sys.argv[1])
a, b = (Image.open(w / name).convert('RGB') for name in ('official.png','jit.ppm'))
assert a.size == b.size == (320, 200)
assert a.crop((0, 0, 30, 40)).getbbox() is not None, "missing HUD"
assert a.crop((150, 100, 230, 200)).getbbox() is not None, "missing transformed sprite"
assert not ImageChops.difference(a, b).getbbox(), "different RGB pixels"
assert sum(line.startswith('CAM ') for line in (w / 'jit.log').read_text().splitlines()) == 13
print('PASS 13 camera and transform trace lines, 64,000 RGB pixels match')
PY
