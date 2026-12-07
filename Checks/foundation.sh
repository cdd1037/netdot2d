#!/usr/bin/env bash
# One build workspace. The visual portion requires DISPLAY; core trace is headless.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
w="$(mktemp -d)"
echo "Foundation evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- \
 res://FoundationMain.tscn "$w/pack" res://FoundationVisual.tscn
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
 "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack"
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" SDL_VIDEODRIVER=offscreen
dotnet "$dll" "$w/pack" "$w/jit.ppm" --scenes >"$w/jit.log"
timeout 25 "$GODOT" --headless --fixed-fps 60 --path "$w/GodotDemo" res://FoundationMain.tscn >"$w/official.log" 2>&1
diff -u <(grep '^BASE ' "$w/official.log") <(grep '^BASE ' "$w/jit.log")
test "$(grep -c '^BASE ' "$w/jit.log")" = 13
echo "PASS 13 traces: atlas animation with variable frame times, loop and backward one-shot, physics timer, idle tween and transform track"
if [[ -n "${DISPLAY:-}" ]]; then
  python3 - "$w" <<'PY'
import json,sys
from pathlib import Path
w=Path(sys.argv[1])
p=w/'pack'/'scene.json'
pack=json.loads(p.read_text())
pack['Nodes']=pack['Scenes']['res://FoundationVisual.tscn']
p.write_text(json.dumps(pack))
PY
  dotnet "$dll" "$w/pack" "$w/visual.ppm" --size=320x200 >"$w/visual.log"
  timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://CameraVerify.tscn \
      -- "$w/official.png" res://FoundationVisual.tscn >"$w/visual-official.log" 2>&1
  python3 - "$w" <<'PY'
from PIL import Image,ImageChops
from pathlib import Path
import sys
w=Path(sys.argv[1])
a,b=[Image.open(w/s).convert('RGB') for s in ('official.png','visual.ppm')]
assert a.getbbox() and not ImageChops.difference(a,b).getbbox()
print('PASS cropped, flipped and transformed sprite matches all 64,000 reference RGB pixels')
PY
fi
