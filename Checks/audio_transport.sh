#!/usr/bin/env bash
# Compare San9 dynamic map WAV/Vorbis through existing mixer.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
source "$here/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Audio transport evidence: $w"
check_stage "$w"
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

check_scene "$w/GodotDemo/AudioTransportProbe.tscn" "res://AudioTransport/AudioTransportProbe.cs" "AudioTransportProbe" "Node2D"
check_prepare_author "$w/GodotDemo" "$w/import.log"
check_export "$w/GodotDemo" 30 res://AudioTransportProbe.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_gpu "$w/libnetdot2d_gpu.so"
check_build_audio "$w/libnetdot2d_audio.so"
check_jit "$w" -p:NetDot2DProbeSources="$p" -p:NetDot2DAudio=true
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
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
