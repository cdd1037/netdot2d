#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET}"
w=$(mktemp -d)
echo "Screen effects evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/ScreenEffects"
cp "$here/"*.gdshader "$p/ScreenEffects/"
cp "$here/Checker.cs.in" "$p/ScreenEffects/ScreenChecker.cs"
cp "$here/Scene.tscn" "$p/ScreenEffects.tscn"
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://ScreenEffects.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p/ScreenEffects" -p:NetDot2DNodeProfile=scene
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame" --size 320x200,448x264,320x200
check_pack_inspect "$w/pack/scene.ndb" "$w/scene-view.json"
mkdir "$w/program-views"
for file in "$w/pack/programs/"*.ndb; do
    check_pack_inspect "$file" "$w/program-views/$(basename "$file" .ndb).json"
done
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
from pathlib import Path
import json,sys
from pixels import ppm_pixels
root=Path(sys.argv[1])
metas=[json.loads(p.read_text()) for p in (root/"program-views").glob("*.json")]
assert sum(m["ScreenMipmaps"] for m in metas)==2
nodes=json.loads((root/"scene-view.json").read_text())["Nodes"]
assert [n["BackBuffer"]["Mode"] for n in nodes if n["Kind"]=="BackBufferCopy"]==[0,1,2,1,1,2]
red=(255,0,0);green=(0,255,0);magenta=(255,0,255)
for i,(w,h) in enumerate(((320,200),(448,264),(320,200)),1):
    pixel=ppm_pixels(root/f"frame.{i}.ppm",w,h)
    points={(10,12):red,(28,12):red,(40,12):green,(84,12):green,(96,12):red,
        (20,118):red,(80,159):magenta,(130,158):(255,255,0),(137,158):magenta}
    for point,want in points.items():
        assert pixel(*point)==want,(i,point,pixel(*point),want)
    for x in (16,33,50):
        assert all(127<=v<=128 for v in pixel(x,159)),(i,x,pixel(x,159))
assert (root/"frame.1.ppm").read_bytes()==(root/"frame.3.ppm").read_bytes()
print("PASS implicit reuse, disabled/region/full copies, mip snapshots, scissor restore and resize")
PY
