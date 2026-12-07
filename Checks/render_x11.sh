#!/usr/bin/env bash
# One JIT build and one official X11 render. Run with an available X11 DISPLAY.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?X11 DISPLAY for the official renderer}"
case "${1:-camera}" in
    camera) scene=CameraMain; tag=CAM ;;
    tiles) scene=TileMain; tag=TILE ;;
    *) echo "Usage: $0 [camera|tiles]" >&2; exit 2 ;;
esac
w="$(mktemp -d)"
echo "$scene evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- "res://$scene.tscn" "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
if [[ "$tag" == TILE ]]; then
    sed 's/^tile_size = /tile_shape = 1\ntile_size = /' "$w/GodotDemo/TileMain.tscn" >"$w/GodotDemo/Unsupported.tscn"
    if timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://Unsupported.tscn "$w/unsupported" >"$w/unsupported.log" 2>&1; then
        echo "Expected the isometric fixture to be rejected" >&2; exit 1
    fi
    grep 'only orthogonal TileSet grids are supported' "$w/unsupported.log"
fi
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
  "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack"
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  dotnet "$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll" "$w/pack" "$w/jit.ppm" >"$w/jit.log"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
  res://CameraVerify.tscn -- "$w/official.png" "res://$scene.tscn" >"$w/official.log" 2>&1
diff -u <(grep "^$tag " "$w/official.log") <(grep "^$tag " "$w/jit.log")
python3 - "$w" "$tag" <<'PY'
from PIL import Image, ImageChops
from pathlib import Path
import json, sys
w = Path(sys.argv[1])
tag = sys.argv[2]
a, b = (Image.open(w / name).convert('RGB') for name in ('official.png','jit.ppm'))
assert a.size == b.size == (320, 200)
assert not ImageChops.difference(a, b).getbbox(), "different RGB pixels"
lines = sum(line.startswith(tag + ' ') for line in (w / 'jit.log').read_text().splitlines())
if tag == 'CAM':
    assert a.crop((0, 0, 30, 40)).getbbox(), "missing HUD"
    assert a.crop((150, 100, 230, 200)).getbbox(), "missing transformed sprite"
    assert lines == 13
else:
    assert lines == 4 and b.getbbox(), "missing tile render"
    nodes = json.loads((w / 'pack' / 'scene.json').read_text())['Nodes']
    assert sum(len(n['Tiles']['Cells']) // 3 for n in nodes if n['Tiles']) == 622
    assert len(list((w / 'pack' / 'textures').iterdir())) == 2, "atlas assets not deduplicated"
print(f'PASS {lines} {tag} trace lines, 64,000 RGB pixels match')
PY
