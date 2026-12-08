#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
source "$root/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET}"
w=$(mktemp -d)
echo "SubViewport evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/SubViewportProbe"
cp "$here/Probe.cs.in" "$p/SubViewportProbe/ViewportProbe.cs"
cp "$here/World.cs.in" "$p/SubViewportProbe/ViewportWorld.cs"
cp "$here/Scene.tscn" "$p/SubViewportProbe.tscn"
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://SubViewportProbe.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p/SubViewportProbe" -p:NetDot2DNodeProfile=scene
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" "$w/pack" "$w/frame" --size=320x200,448x264
python3 - "$w" <<'PY'
import sys
from pathlib import Path
root=Path(sys.argv[1])
def capture(n, width, height):
    data=(root/f"frame.{n}.ppm").read_bytes()
    prefix=f"P6\n{width} {height}\n255\n".encode()
    assert data.startswith(prefix)
    assert len(data)-len(prefix)==width*height*3
    def get(x,y):
        i=len(prefix)+(y*width+x)*3
        return tuple(data[i:i+3])
    return get

for i,(w,h) in enumerate(((320,200),(448,264)),1):
    p=capture(i,w,h)
    assert p(25,25) in ((0,127,128),(0,128,127),(0,128,128)),p(25,25)
    assert p(244,24)==p(25,25),(p(244,24),p(25,25))
    assert p(90,40)==(0,0,255),p(90,40)
    assert p(39,67)==(255,255,255),p(39,67)
    assert p(260,110)==(255,0,0),p(260,110)  # Once must not redraw after resizing main viewport.
    assert p(38,35)==p(25,25)
    assert p(150 if i==1 else 214,68)==(255,255,0)
    if i==2:
        assert p(150,68)==(0,0,255),p(150,68)  # Right anchor follows the resized offscreen buffer.
print("PASS SubViewportContainer and authored ViewportTexture pixels, independent camera, resize, alpha and UPDATE_ONCE")
PY
