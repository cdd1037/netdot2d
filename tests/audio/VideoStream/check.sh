#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "VideoStream source evidence: $w"
p="$w/project"
mkdir -p "$p/Probe"
cp "$here/Probe.cs.in" "$p/Probe/VideoSceneProbe.cs"
printf 'config_version=5\n[display]\nwindow/size/viewport_width=96\nwindow/size/viewport_height=64\n' >"$p/project.godot"
ffmpeg -v error -f lavfi -i 'testsrc2=s=96x64:r=12:d=1' \
    -f lavfi -i 'sine=f=997:r=44100:d=1' -c:v libtheora -c:a libvorbis "$p/clip.ogv"
cat >"$p/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe/VideoSceneProbe.cs" id="1"]
[ext_resource type="VideoStreamTheora" path="res://clip.ogv" id="2"]

[node name="Entry" type="Node2D"]
script = ExtResource("1")
[node name="Movie" type="VideoStreamPlayer" parent="."]
offset_right = 96.0
offset_bottom = 64.0
stream = ExtResource("2")
autoplay = true
speed_scale = 0.5
expand = true
bus = &"Bgm"
buffering_msec = 250
SCENE
cat >"$p/default_bus_layout.tres" <<'BUSES'
[gd_resource type="AudioBusLayout" format=3]
[resource]
bus/0/name = &"Master"
bus/0/send = &""
bus/1/name = &"Bgm"
bus/1/volume_db = -3.0
bus/1/send = &"Master"
BUSES
check_build_bridge "$w/bridge" --profile full ogv
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet "$cli" export "$p" res://Entry.tscn -o "$w/pack" --bridge "$w/bridge/libnetdot2d.so"
test "$(find "$w/pack/videos" -type f | wc -l)" -eq 1
cmp "$p/clip.ogv" "$w"/pack/videos/*.ogv
dotnet "$cli" dev shaders "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$p/Probe" -p:NetDot2DIncludeSamples=false -p:NetDot2DNodeProfile=scene -p:NetDot2DAudio=true
check_runtime_path "$w/bridge"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
dll=$(check_jit_dll "$w")
mkdir "$w/only"
dotnet "$cli" dev pack bundle "$w/pack" "$w/only/game.ndpack"
if [[ "${NETDOT2D_VERIFY_VIDEO_PUBLISH:-}" == 1 ]]; then
    cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><ProjectReference Include="$root/src/Compatibility/NetDot2D.Compatibility.csproj" /></ItemGroup>
</Project>
XML
    NETDOT2D_OGV=ON dotnet "$cli" build --pack "$w/pack" --game-project "$p/Game.csproj" -o "$w/published"
    test "$(find "$w/published/pack/videos" -type f | wc -l)" -eq 1
    cmp "$p/clip.ogv" "$w"/published/pack/videos/*.ogv
    dotnet "$cli" dev pack bundle "$w/published/pack" "$w/only/published.ndpack"
    rm -r "$w/published/pack"
fi
rm -r "$w/pack" "$p"
if [[ "${NETDOT2D_VERIFY_VIDEO_PUBLISH:-}" == 1 ]]; then
    timeout 12 dotnet "$w/published/NetDot2D.Runtime.dll" "$w/only/published.ndpack" -- live | tee "$w/published.log"
    grep -Fxq 'VIDEO Finished' "$w/published.log"
fi
dotnet "$dll" capture "$w/only/game.ndpack" "$w/frame.ppm" --audio "$w/mix.f32"
for mode in engine script freeze freeze-engine; do
    dotnet "$dll" capture "$w/only/game.ndpack" "$w/$mode.ppm" --audio "$w/$mode.f32" -- "$mode"
done
for mode in default engine script resume; do
    timeout 12 dotnet "$dll" "$w/only/game.ndpack" -- live "$mode" | tee "$w/$mode.log"
    grep -Fxq 'VIDEO Finished' "$w/$mode.log"
done
python3 - "$w" <<'PY'
from array import array
from pathlib import Path
import sys
w = Path(sys.argv[1])
assert len(set((w/'frame.ppm').read_bytes()[-96*64*3:])) > 16
# The fixture is a 997 Hz sine. Compare zero crossings away from startup, verifying
# audio advances at the same multiplier as video, including the product of both rates.
for name, speed in [('mix', .5), ('engine', 1), ('script', 2)]:
    mono = array('f', (w/f'{name}.f32').read_bytes())[2*200:2*4000:2]
    assert max(mono) > .05, name
    rising = sum(a <= 0 < b for a, b in zip(mono, mono[1:]))
    hz = rising * 48000 / (len(mono) - 1)
    assert abs(hz - 997*speed) < 16, (name, hz)
for name in ['freeze', 'freeze-engine']:
    assert not any(array('f', (w/f'{name}.f32').read_bytes())), name
PY
echo 'PASS authored VideoStreamPlayer: exported OGV, resource lookup, autoplay, rendered pixels, PCM and Finished from a standalone archive'
