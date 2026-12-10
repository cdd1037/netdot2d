#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "Audio node lifetime evidence: $w"
mkdir "$w/project"
cp "$here/Probe.cs.in" "$w/project/AudioExitProbe.cs"
printf 'config_version=5\n[display]\nwindow/size/viewport_width=32\nwindow/size/viewport_height=16\n' >"$w/project/project.godot"
check_scene "$w/project/Entry.tscn" res://AudioExitProbe.cs Entry Node2D
python3 - "$w" <<'PY'
from pathlib import Path
from struct import pack
import sys, wave
root=Path(sys.argv[1])
for name,levels in [('steps',[4096,8192,12288,16384]),('clock',[1024])]:
    with wave.open(str(root/(name+'.wav')), 'wb') as out:
        out.setparams((1,2,48000,0,'NONE','not compressed'))
        out.writeframes(b''.join(pack('<h', level)*480 for level in levels))
PY
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet "$cli" export "$w/project" res://Entry.tscn -o "$w/pack"
dotnet "$cli" dev shaders "$w/pack"
check_build_bridge "$w/bridge" --profile full
check_jit "$w" -p:NetDot2DIncludeSamples=false -p:NetDot2DAudio=true -p:NetDot2DProbeSources="$w/project"
check_runtime_path "$w/bridge"
SDL_AUDIODRIVER=dummy SDL_VIDEODRIVER=offscreen timeout 20 dotnet "$(check_jit_dll "$w")" \
    capture "$w/pack" "$w/frame.ppm" --audio "$w/mix.f32" -- "$w" | tee "$w/log"
grep -Fxq 'AUDIO EXIT PASS' "$w/log"
python3 - "$w/mix.f32" <<'PY'
from array import array
from pathlib import Path
import sys
samples=array('f',Path(sys.argv[1]).read_bytes())
assert len(samples)==32*480*2
for block,value in enumerate((.15625,.03125,.28125,0)):
    assert all(abs(sample-value)<1e-6 for sample in samples[block*960:(block+1)*960]), (block,value)
assert not any(samples[4*960:])
print('PASS audio detach pauses PCM, reattach resumes sample position and free stops')
PY
