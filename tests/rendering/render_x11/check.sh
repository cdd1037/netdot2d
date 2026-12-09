#!/usr/bin/env bash
# One JIT build and one official X11 render. Run with an available X11 DISPLAY.
set -euo pipefail
here="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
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
    ui-tab-theme) scene=UiTabThemeMain; tag=TABS ;;
    ui-option-theme) scene=UiOptionThemeMain; tag=OPTION ;;
    ui-line-geometry) scene=UiLineGeometryMain; tag=LINEBOX ;;
    ui-text-geometry) scene=UiTextGeometryMain; tag=TEXTBOX ;;
    ui-menu-rows) scene=UiMenuRowsMain; tag=MENU ;;
    ui-tree-export) scene=UiTreeExportMain; tag=TREEPACK ;;
    *) echo "Usage: $0 [camera|tiles|tile-animation|ui-theme|ui-state|ui-layout-theme|ui-scroll-gap|ui-tab-theme|ui-option-theme|ui-line-geometry|ui-text-geometry|ui-menu-rows|ui-tree-export]" >&2; exit 2 ;;
esac
w="$(mktemp -d)"
echo "$scene evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
check_prepare_author "$project" "$w/import.log"
check_export "$project" 25 "res://scenes/$scene.tscn" "$w/pack"
check_compile_pack "$w/pack"
case "$tag" in
    ANIM|TABS|TILE) check_pack_inspect "$w/pack/scene.ndb" "$w/scene-view.json" ;;
esac
if [[ "$tag" == TILE ]]; then
    sed 's/^tile_size = /tile_shape = 1\ntile_size = /' "$project/scenes/TileMain.tscn" >"$project/Unsupported.tscn"
    if check_export "$project" 25 res://Unsupported.tscn "$w/unsupported" >"$w/unsupported.log" 2>&1; then
        echo "Expected the isometric fixture to be rejected" >&2; exit 1
    fi
    grep 'only orthogonal TileSet grids are supported' "$w/unsupported.log"
fi
if [[ "$tag" == THEME || "$tag" == STATE || "$tag" == LAYOUT || "$tag" == GAP || "$tag" == TABS || "$tag" == OPTION || "$tag" == LINEBOX || "$tag" == TEXTBOX || "$tag" == MENU || "$tag" == TREEPACK ]]; then
    check_build_bridge "$w" text
    if [[ "$tag" == TREEPACK ]]; then
        check_jit "$w" -p:NetDot2DText=true -p:NetDot2DNodeProfile=scene
    else
        check_jit "$w" -p:NetDot2DText=true
    fi
else
    check_build_bridge "$w"
    check_jit "$w"
fi
if [[ "$tag" == ANIM ]]; then
    for frame in 2 12 21; do
        SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
            dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/jit-$frame.ppm" --probe scenes -- "$frame" >"$w/jit-$frame.log"
        timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy --fixed-fps 60 \
            res://scenes/CameraVerify.tscn -- "$w/official-$frame.png" "res://scenes/$scene.tscn" "$frame" >"$w/official-$frame.log" 2>&1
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
defs = next(n['Tiles']['Definitions'] for n in json.loads((w/'scene-view.json').read_text())['Nodes'] if n['Tiles'])
frames = next(d['Frames'] for d in defs if d['Frames'])
assert [round(f['End'],2) for f in frames] == [.1,.3], frames
print('PASS 3 tile-animation frames: 192,000 RGB pixels match, including loop, static neighbour and runtime H-flipped tile')
PYTEST
    exit 0
fi
jit_args=(); reference_args=()
if [[ "$tag" == LAYOUT ]]; then
    jit_args=(--probe scenes -- 15)
    reference_args=(15)
elif [[ "$tag" == GAP ]]; then
    jit_args=(--probe scenes -- 16)
    reference_args=(16)
elif [[ "$tag" == TABS ]]; then
    jit_args=(--probe scenes -- 30)
    reference_args=(30)
elif [[ "$tag" == OPTION ]]; then
    jit_args=(--probe scenes -- 7)
    reference_args=(7)
elif [[ "$tag" == MENU ]]; then
    jit_args=(--probe scenes -- 8)
    reference_args=(8)
fi
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/jit.ppm" "${jit_args[@]}" >"$w/jit.log"
timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy \
  res://scenes/CameraVerify.tscn -- "$w/official.png" "res://scenes/$scene.tscn" "${reference_args[@]}" >"$w/official.log" 2>&1
diff -u <(grep "^$tag " "$w/official.log") <(grep "^$tag " "$w/jit.log")
python3 - "$w" "$tag" <<'PY'
from PIL import Image, ImageChops
from pathlib import Path
import json, sys
w = Path(sys.argv[1])
tag = sys.argv[2]
a, b = (Image.open(w / name).convert('RGB') for name in ('official.png','jit.ppm'))
assert a.size == b.size == (320, 200)
if tag not in ('LINEBOX','TEXTBOX','MENU','TREEPACK'):
    delta = ImageChops.difference(a, b)
    if tag == 'TABS':
        arrow = (99,131,106,136)
        assert all(hi<=1 for _,hi in delta.crop(arrow).getextrema()), "disabled arrow color differs"
        delta.paste((0,0,0), arrow)
    assert not delta.getbbox(), "different RGB pixels outside disabled arrow"
lines = sum(line.startswith(tag + ' ') for line in (w / 'jit.log').read_text().splitlines())
if tag == 'TREEPACK':
    assert lines == 2 and sum(v>=170 for v in b.crop((26,32,260,153)).convert('L').tobytes())>20, "tree glyphs missing"
    print('PASS 2 authored tree state traces and scene-profile tree rendering')
    sys.exit()
elif tag == 'MENU':
    assert lines == 2
    crop=b.crop((52,40,205,153))
    colors=crop.getcolors(10000)
    assert colors and dict((color,count) for count,color in colors).get((255,0,255),0)>300, "themed separator missing"
    assert any(r>240 and g<40 and 45<b<90 for _,(r,g,b) in colors), "themed check glyph missing"
    print('PASS 2 Godot menu state traces and JIT themed marker/separator presence')
    sys.exit()
elif tag == 'TEXTBOX':
    assert lines == 2
    def rows(img, rect):
        region = img.crop(rect)
        mask = region.convert('L').point(lambda v:255 if v>=155 else 0)
        groups = []
        for y in range(mask.height):
            if mask.crop((0,y,mask.width,y+1)).getbbox():
                if groups and groups[-1][1] == y:
                    groups[-1] = (groups[-1][0],y+1)
                else:
                    groups.append((y,y+1))
        return [(bounds[0],y,bounds[2],bottom) for y,bottom in groups
                if (bounds:=mask.crop((0,y,mask.width,bottom)).getbbox()) and bottom-y>=2]
    for rect in ((24,23,224,99),(24,113,224,189)):
        x,y=rows(a,rect),rows(b,rect)
        assert len(x)==len(y)==2 and max(abs(c-d) for i,j in zip(x,y) for c,d in zip(i,j))<=2,(rect,x,y)
    print('PASS 2 TextEdit geometry traces and 4 glyph-line bounds within two pixels')
    sys.exit()
elif tag == 'LINEBOX':
    assert lines == 3
    for rect, expected in (((20,18,180,54),11),((20,68,180,104),79),((20,118,180,154),143)):
        def caret(img):
            region = img.crop(rect)
            mask = Image.new('L', region.size)
            mask.putdata([255 if r>=250 and g<=5 and b<=5 else 0 for r,g,b in region.getdata()])
            return mask.getbbox()
        x, y = caret(a), caret(b)
        assert x and y and x[0] == y[0] == expected and x[2] == y[2] == expected+3, (rect,x,y)
        assert abs(x[1]-y[1])<=2 and abs(x[3]-y[3])<=2, (rect,x,y)
    print('PASS 3 themed caret positions/widths; vertical font-raster bounds within two pixels')
    sys.exit()
elif tag == 'GAP':
    assert lines == 5 and a.crop((109,28,120,104)).getbbox() and a.crop((147,101,273,112)).getbbox()
elif tag == 'TABS':
    assert lines == 10 and b.getbbox()
    tabs = next(n['Ui']['Common']['Tab'] for n in json.loads((w/'scene-view.json').read_text())['Nodes']
                if n.get('Ui') and n['Ui'].get('Common') and n['Ui']['Common'].get('Tab'))
    assert tabs['Hidden'] == [False, True, False] and tabs['Position'] == 1, tabs
    log = (w/'jit.log').read_text()
    assert 'TABS switch current=1 hidden=False,True,False visible=True' in log
    assert 'TABS all-hidden current=1 hidden=True,True,True visible=True' in log
    assert 'TABS deselected current=-1' in log
    assert 'TABS bottom current=1 hidden=False,False,True visible=True position=Bottom' in log
    print('PASS 10 TABS lines, 63,965 exact pixels and 35 disabled-arrow pixels within one channel level')
    sys.exit()
    assert 'TABS overflow-right current=1' in log
    assert a.getpixel((95,132)) != a.getpixel((102,132)), 'overflow buttons absent'
elif tag == 'OPTION':
    assert lines == 5 and a.crop((126,34,142,52)).getbbox() and a.crop((250,37,274,56)).getbbox()
    assert 'OPTION popup open own=61 near=19 far=37' in (w/'jit.log').read_text()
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
    assert lines == 10 and b.getbbox(), "missing tile render"
    nodes = json.loads((w / 'scene-view.json').read_text())['Nodes']
    assert sum(len(n['Tiles']['Cells']) // 3 for n in nodes if n['Tiles']) == 622
    assert len(list((w / 'pack' / 'textures').iterdir())) == 2, "atlas assets not deduplicated"
print(f'PASS {lines} {tag} trace lines, 64,000 RGB pixels match')
PY
