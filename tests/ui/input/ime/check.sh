#!/usr/bin/env bash
# SDL event injection. Pass a compiled NetDot2D pack with a usable CJK ProjectFont.
set -euo pipefail
case_dir="$(cd "$(dirname "$0")" && pwd)"
here="$(cd "$case_dir/../../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
pack="$(realpath "${1:?Path to a compiled pack with a CJK project font}")"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 display}"
w="$(mktemp -d)"
echo "IME evidence: $w"
mkdir -p "$w/pack" "$w/native"
cp -a "$pack"/{fonts,programs} "$w/pack/"
check_pack_inspect "$pack/scene.ndb" "$w/input-view.json"
python3 - "$w/input-view.json" "$w/ime-fixture.json" <<'PY'
import json,sys
src=json.load(open(sys.argv[1]))
out=dict(Version=10,Width=320,Height=230,ProjectFont=src["ProjectFont"],Nodes=[dict(
    Parent=-1,Name="IME",Kind="Control",Script="ImeProbe",Width=320,Height=230,Fields={}
)])
json.dump(out,open(sys.argv[2],"w"))
PY
check_pack_encode "$w/ime-fixture.json" "$w/pack/scene.ndb"
cat >"$w/pack/Bindings.g.cs" <<'CS'
using Godot;
using NetDot2D.Pack;
namespace NetDot2D.Runtime;
internal static class Bindings
{
    public static Node Create(NodeRecord record,Assets assets)=>new ImeProbe();
}
CS
check_build_bridge "$w/native" text
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$case_dir/events.c" -lSDL3 -o "$w/native/libime_events.so"
dotnet build "$here/src/Runtime" -c Release --artifacts-path "$w/build" -m:1 --disable-build-servers \
    -p:NetDot2DPack="$w/pack" -p:NetDot2DProbeSources="$case_dir" -p:NetDot2DText=true >"$w/build.log" 2>&1 || { cat "$w/build.log"; exit 1; }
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
