#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
work=$(mktemp -d)
echo "Client runtime evidence: $work"
project="$work/Client Game"
mkdir -p "$project" "$work/bridge"
check_build_bridge "$work/bridge" full
native="$work/bridge"
check_runtime_path "$native"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
cp "$here/Probe.cs.in" "$project/Probe.cs"
cat >"$project/Probe.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
cat >"$project/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=96
window/size/viewport_height=72
GODOT
check_scene "$project/Entry.tscn" res://Probe.cs Probe Node2D
ffmpeg -hide_banner -loglevel error -f lavfi -i "sine=frequency=997:sample_rate=48000:duration=3"     -codec:a libmp3lame "$work/tone.mp3"
dotnet build "$project" -c Release -m:1 -p:UseSharedCompilation=false
timeout 30 dotnet run --project "$project" -c Release --no-build -- -- dev "$project" "$work/tone.mp3" | tee "$work/dev.log"
dotnet publish "$project" -c Release --no-build -o "$work/published"
test ! -e "$work/published/netdot2d.devroot"
timeout 30 dotnet "$work/published/Probe.dll" -- publish "$project" "$work/tone.mp3" | tee "$work/publish.log"
grep -Fxq CLIENT_RUNTIME_OK "$work/dev.log"
grep -Fxq CLIENT_RUNTIME_OK "$work/publish.log"
echo 'PASS client runtime through standard dotnet run and publish'
