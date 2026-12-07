#!/usr/bin/env bash
# Compare San9 dynamic map WAV/Vorbis through existing mixer.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Audio transport evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
p="$w/GodotDemo/AudioTransport"; mkdir -p "$p"
cp "$here/Checks/AudioTransport/AudioTransportProbe.cs.in" "$p/AudioTransportProbe.cs"
python3 - "$w" <<'PY_WAV'
from pathlib import Path
from struct import pack
import sys,wave
out=Path(sys.argv[1])
for name,frames,amplitude in (("clock",480,1024),("held",1440,4096),("middle",960,8192),("short",480,4096)):
    with wave.open(str(out/(name+".wav")),"wb") as wav:
        wav.setparams((1,2,48000,0,"NONE","not compressed"))
        wav.writeframes(pack("<h",amplitude)*frames)
PY_WAV

cat >"$w/GodotDemo/AudioTransportProbe.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://AudioTransport/AudioTransportProbe.cs" id="1"]
[node name="AudioTransportProbe" type="Node2D"]
script=ExtResource("1")
SCENE
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
export_tool=(timeout 30 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://AudioTransportProbe.tscn)
"${export_tool[@]}" "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
"${CC:-cc}" -shared -fPIC -O2 -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" "$here/Native/audio.c" -lSDL3 -o "$w/libslim2d_audio.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false \
    -p:Slim2DPack="$w/pack" -p:Slim2DProbeSources="$p" -p:Slim2DAudio=true
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
SDL_AUDIODRIVER=dummy SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$dll" "$w/pack" "$w/jit.ppm" "$w/mix.f32" -- "$w" >"$w/jit.log" 2>&1
grep '^AUDIO_TRANSPORT ' "$w/jit.log"
python3 - "$w" <<'PY_CHECK'
from array import array
from pathlib import Path
import sys
samples=array("f",(Path(sys.argv[1])/"mix.f32").read_bytes())
assert len(samples)==32*480*2
for block,value in enumerate((.03125,.5,.375,.125,0)):
    assert all(abs(sample-value)<1e-6 for sample in samples[block*960:(block+1)*960]),block
print("PASS paused cursor remains still, then three voices mix and finish independently")
PY_CHECK
