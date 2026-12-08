#!/usr/bin/env bash
# SDL event injection. Pass a compiled NetDot2D pack with a usable CJK ProjectFont.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
source "$here/Checks/lib/runtime.sh"
pack="$(realpath "${1:?Path to a compiled pack with a CJK project font}")"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 display}"
w="$(mktemp -d)"
echo "IME evidence: $w"
mkdir -p "$w/pack" "$w/native"
cp -a "$pack"/{fonts,programs} "$w/pack/"
python3 - "$pack/scene.json" "$w/pack/scene.json" <<'PY'
import json,sys
src=json.load(open(sys.argv[1]))
out=dict(Version=7,Width=320,Height=230,ProjectFont=src["ProjectFont"],Nodes=[dict(
    Parent=-1,Name="IME",Kind="Control",Script="ImeProbe",Width=320,Height=230,Fields={}
)])
json.dump(out,open(sys.argv[2],"w"))
PY
cat >"$w/pack/Bindings.g.cs" <<'CS'
using Godot;
using NetDot2D.Pack;
namespace NetDot2D.Runtime;
internal static class Bindings
{
    public static Node Create(NodeRecord record,Assets assets)=>new ImeProbe();
}
CS
check_build_gpu "$w/native/libnetdot2d_gpu.so"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Checks/Ime/events.c" -lSDL3 -o "$w/native/libime_events.so"
check_build_text "$w/native/libnetdot2d_text.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 --disable-build-servers \
    -p:NetDot2DPack="$w/pack" -p:NetDot2DProbeSources="$here/Checks/Ime" -p:NetDot2DText=true >"$w/build.log" 2>&1 || { cat "$w/build.log"; exit 1; }
LD_LIBRARY_PATH="$w/native:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" SDL_VIDEODRIVER=x11 \
    timeout 35 dotnet "$w/build/bin/NetDot2D.Runtime/release/NetDot2D.Runtime.dll" "$w/pack" -- "$w" >"$w/run.log" 2>&1 &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
python3 - "$w" <<'PY'
from PIL import ImageGrab
from pathlib import Path
import os,sys,time
root=Path(sys.argv[1])
for frame in (1,7):
    signal=root/f"frame-{frame}.ready"
    stop=time.monotonic()+8
    while not signal.exists():
        assert time.monotonic()<stop, (root/"run.log").read_text()
        time.sleep(.03)
    time.sleep(.18)
    shot=ImageGrab.grab(xdisplay=os.environ["DISPLAY"]).convert("RGB")
    shot.save(root/f"frame-{frame}.png")
    assert bytes((255,0,255))*12 in shot.tobytes(),"Missing the IME composition underline"
    signal.with_suffix(".ready.done").touch()
PY
wait "$pid" || { cat "$w/run.log"; exit 1; }
cat "$w/run.log"
grep -q '^PASS SDL IME' "$w/run.log"
