#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
p="$w/Game"
mkdir -p "$p"
cp "$root/tests/ui/controls/MenuInteraction/Probe.cs.in" "$p/MenuInteractionProbe.cs"
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=320
window/size/viewport_height=210
GODOT
check_scene "$p/Entry.tscn" res://MenuInteractionProbe.cs Entry Node2D
check_build_bridge "$w/native" --embed-sdl --profile full
cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$w/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$p/Game.csproj" -m:1 -p:UseSharedCompilation=false
(
    check_runtime_path "$w/native"
    export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
    timeout 25 "$p/bin/Debug/net10.0/Game" | tee "$w/result.log"
)
grep -Fxq 'PASS menu press, hover switch, release activation, modal input and focus' "$w/result.log"
