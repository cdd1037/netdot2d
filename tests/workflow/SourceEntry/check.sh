#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
echo "Source entry evidence: $w"
p="$w/project"
mkdir -p "$p/Probe"
cp "$here/Entry.tscn" "$p/"
cp "$here/Probe.cs.in" "$p/Probe/SourceEntryProbe.cs"
cat >"$p/Extra.tscn" <<'SCENE'
[gd_scene format=3]

[node name="Extra" type="Timer"]
wait_time = 2.5
one_shot = true
SCENE
printf 'config_version=5\n[display]\nwindow/size/viewport_width=96\nwindow/size/viewport_height=72\n' >"$p/project.godot"
python3 - "$p/tile.png" <<'PY'
import pathlib, struct, sys, zlib
def chunk(t,b):
    return struct.pack(">I",len(b))+t+b+struct.pack(">I",zlib.crc32(t+b))
pixels=bytes((0,255,0,0,0,255,0,0,0,0,255,255,255,255))
pathlib.Path(sys.argv[1]).write_bytes(b"\x89PNG\r\n\x1a\n"+
    chunk(b"IHDR",struct.pack(">IIBBBBB",2,2,8,2,0,0,0))+
    chunk(b"IDAT",zlib.compress(pixels))+chunk(b"IEND",b""))
PY
if [[ -z "${NETDOT2D_ENTRY_BRIDGE:-}" ]]; then
    NETDOT2D_NATIVE_DEPS="${NETDOT2D_NATIVE_DEPS:-static}" check_build_bridge "$w"
    bridge="$w/libnetdot2d.so"
else
    bridge="$NETDOT2D_ENTRY_BRIDGE"
fi
env -u GODOT -u NETDOT2D_GODOT_SRC dotnet run --project "$root/tools/NetDot2D.Cli" -- export \
    "$p" res://Entry.tscn -o "$w/pack" --bridge "$bridge" -- --texture res://tile.png res://Extra.tscn
test ! -e "$p/.godot"
NETDOT2D_SHADERC="$w/no-compiler" check_compile_pack "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$p/Probe" -p:NetDot2DNodeProfile=scene -p:NetDot2DText=true
export LD_LIBRARY_PATH="$(dirname "$bridge")${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame.ppm" -- "$w/pack" >"$w/run.log"
grep -Fxq 'ENTRY True/3.5/7 Choose folder/OpenDir/Filesystem/True/*.png; PNG' "$w/run.log"
grep -Fxq 'ENTRY dynamic label and bold advance' "$w/run.log"
grep -Fxq 'ENTRY packed atlas cursor pixels' "$w/run.log"
grep -Fxq 'ENTRY named scene and resource index' "$w/run.log"
grep -Fxq 'ENTRY offset 12/8' "$w/run.log"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w/frame.ppm" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels
p=ppm_pixels(Path(sys.argv[1]),96,72)
red, green, blue, white=(255,0,0),(0,255,0),(0,0,255),(255,255,255)
expected=((red,green),(blue,white))
for y in range(3):
    for x in range(5):
        assert p(6+x,8+y)==expected[y%2][x%2],(x,y,p(6+x,8+y))
assert p(11,8) not in (red,green,blue,white)
assert p(22,22)==blue
PY
echo 'PASS source entry: scroll offsets, directory dialog, tiled pixels and packed/named texture snapshots'
