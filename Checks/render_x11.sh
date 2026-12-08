#!/usr/bin/env bash
# One JIT build and one official X11 render. Run with an available X11 DISPLAY.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
source "$here/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?X11 DISPLAY for the official renderer}"
case "${1:-camera}" in
    camera) scene=CameraMain; tag=CAM ;;
    tiles) scene=TileMain; tag=TILE ;;
    tile-animation) scene=TileAnimationMain; tag=ANIM ;;
    ui-theme) scene=UiThemeMain; tag=THEME ;;
    ui-state) scene=UiStateMain; tag=STATE ;;
    ui-layout-theme) scene=UiLayoutThemeMain; tag=LAYOUT ;;
    ui-scroll-gap) scene=UiScrollGapMain; tag=GAP ;;
    *) echo "Usage: $0 [camera|tiles|tile-animation|ui-theme|ui-state|ui-layout-theme|ui-scroll-gap]" >&2; exit 2 ;;
esac
w="$(mktemp -d)"
echo "$scene evidence: $w"
check_stage "$w"
check_prepare_author "$w/GodotDemo" "$w/import.log"
check_export "$w/GodotDemo" 25 "res://$scene.tscn" "$w/pack"
check_compile_pack "$w/pack"
if [[ "$tag" == TILE ]]; then
    sed 's/^tile_size = /tile_shape = 1\ntile_size = /' "$w/GodotDemo/TileMain.tscn" >"$w/GodotDemo/Unsupported.tscn"
    if timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://Unsupported.tscn "$w/unsupported" >"$w/unsupported.log" 2>&1; then
        echo "Expected the isometric fixture to be rejected" >&2; exit 1
    fi
    grep 'only orthogonal TileSet grids are supported' "$w/unsupported.log"
fi
check_build_gpu "$w/libnetdot2d_gpu.so"
if [[ "$tag" == THEME || "$tag" == STATE || "$tag" == LAYOUT || "$tag" == GAP ]]; then
    check_build_text "$w/libnetdot2d_text.so"
    check_jit "$w" -p:NetDot2DText=true
else
    check_jit "$w"
fi
if [[ "$tag" == ANIM ]]; then
    for frame in 2 12 21; do
        SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
            dotnet "$(check_jit_dll "$w")" "$w/pack" "$w/jit-$frame.ppm" --scenes -- "$frame" >"$w/jit-$frame.log"
        timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy --fixed-fps 60 \
            res://CameraVerify.tscn -- "$w/official-$frame.png" "res://$scene.tscn" "$frame" >"$w/official-$frame.log" 2>&1
    done
    python3 - "$w" <<'PYTEST'
from PIL import Image, ImageChops
from pathlib import Path
import json, sys
w = Path(sys.argv[1])
images = []
for n in (2, 12, 21):
    a = Image.open(w / f'official-{n}.png').convert('RGB')
    b = Image.open(w / f'jit-{n}.ppm').convert('RGB')
    assert a.size == b.size == (320, 200)
    assert not ImageChops.difference(a,b).getbbox(), f'pixel mismatch at frame {n}'
    images.append(b)
assert not ImageChops.difference(images[0],images[2]).getbbox(), 'loop must return to first frame'
diff = ImageChops.difference(images[0],images[1])
assert diff.crop((64,64,72,72)).getbbox(), 'authored tile did not animate'
assert diff.crop((136,64,144,72)).getbbox(), 'runtime tile did not animate'
assert not diff.crop((72,64,80,72)).getbbox(), 'static tile changed'
defs = next(n['Tiles']['Definitions'] for n in json.loads((w/'pack'/'scene.json').read_text())['Nodes'] if n['Tiles'])
frames = next(d['Frames'] for d in defs if d['Frames'])
assert [round(f['End'],2) for f in frames] == [.1,.3], frames
print('PASS 3 tile-animation frames: 192,000 RGB pixels match, including loop, static neighbour and runtime H-flipped tile')
PYTEST
    exit 0
fi
jit_args=(); reference_args=()
if [[ "$tag" == LAYOUT ]]; then
    jit_args=(--scenes -- 15)
    reference_args=(15)
elif [[ "$tag" == GAP ]]; then
    jit_args=(--scenes -- 16)
    reference_args=(16)
fi
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  dotnet "$(check_jit_dll "$w")" "$w/pack" "$w/jit.ppm" "${jit_args[@]}" >"$w/jit.log"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy \
  res://CameraVerify.tscn -- "$w/official.png" "res://$scene.tscn" "${reference_args[@]}" >"$w/official.log" 2>&1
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
if tag == 'GAP':
    assert lines == 5 and a.crop((109,28,120,104)).getbbox() and a.crop((147,101,273,112)).getbbox()
elif tag == 'CAM':
    assert a.crop((0, 0, 30, 40)).getbbox(), "missing HUD"
    assert a.crop((150, 100, 230, 200)).getbbox(), "missing transformed sprite"
    assert lines == 16
elif tag == 'THEME':
    assert lines == 5
    assert a.getpixel((19,16)) != (0,0,0), "missing inherited panel background"
    assert a.getpixel((108,100)) != a.getpixel((22,100)), "missing themed progress fill"
elif tag == 'LAYOUT':
    assert lines == 5 and b.getbbox()
    traces = [line for line in (w/'jit.log').read_text().splitlines() if line.startswith('LAYOUT ')]
    assert 'before min=43,37 grid=2,4:' in traces[0]
    assert 'swap min=43,37 grid=6,4:' in traces[1]
    assert 'zero min=40,37' in traces[2]
    assert 'hide min=30,23' in traces[3]
elif tag == 'STATE':
    assert lines == 3 and all(a.crop(r).getbbox() for r in ((22,20,198,62),(212,25,258,148),(23,152,93,183)))
else:
    assert lines == 7 and b.getbbox(), "missing tile render"
    nodes = json.loads((w / 'pack' / 'scene.json').read_text())['Nodes']
    assert sum(len(n['Tiles']['Cells']) // 3 for n in nodes if n['Tiles']) == 622
    assert len(list((w / 'pack' / 'textures').iterdir())) == 2, "atlas assets not deduplicated"
print(f'PASS {lines} {tag} trace lines, 64,000 RGB pixels match')
PY
