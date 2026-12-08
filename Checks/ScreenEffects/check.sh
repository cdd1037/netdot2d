#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
source "$root/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET}"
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
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" "$w/pack" "$w/frame" --size=320x200,448x264,320x200
python3 - "$w" <<'PY'
from pathlib import Path
import json,sys
root=Path(sys.argv[1])
metas=[json.loads(p.read_text()) for p in (root/"pack/programs").glob("*.json")]
assert sum(m["ScreenMipmaps"] for m in metas)==2
nodes=json.loads((root/"pack/scene.json").read_text())["Nodes"]
assert [n["BackBuffer"]["Mode"] for n in nodes if n["Kind"]=="BackBufferCopy"]==[0,1,2,1,1,2]
red=(255,0,0);green=(0,255,0);magenta=(255,0,255)
for i,(w,h) in enumerate(((320,200),(448,264),(320,200)),1):
    data=(root/f"frame.{i}.ppm").read_bytes()
    head=f"P6\n{w} {h}\n255\n".encode()
    assert data.startswith(head)
    def pixel(x,y):
        pos=len(head)+(y*w+x)*3
        return tuple(data[pos:pos+3])
    points={(10,12):red,(28,12):red,(40,12):green,(84,12):green,(96,12):red,
        (20,118):red,(80,159):magenta,(130,158):(255,255,0),(137,158):magenta}
    for point,want in points.items():
        assert pixel(*point)==want,(i,point,pixel(*point),want)
    for x in (16,33,50):
        assert all(127<=v<=128 for v in pixel(x,159)),(i,x,pixel(x,159))
assert (root/"frame.1.ppm").read_bytes()==(root/"frame.3.ppm").read_bytes()
print("PASS implicit reuse, disabled/region/full copies, mip snapshots, scissor restore and resize")
PY
