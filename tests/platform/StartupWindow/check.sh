#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")"; pwd)
root=$(cd "$here/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
: "${DISPLAY:?Use an isolated X11 display (for example xvfb-run -a)}"
work=$(mktemp -d)
app=
trap 'if [ -n "$app" ]; then kill "$app" 2>/dev/null || true; wait "$app" 2>/dev/null || true; fi; rm -rf "$work"' EXIT
p="$work/Game"
mkdir -p "$p"
cp "$here/Probe.cs.in" "$p/StartupProbe.cs"
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=120
window/size/viewport_height=82
GODOT
check_scene "$p/Entry.tscn" res://StartupProbe.cs Entry Control
check_build_bridge "$work/native" --embed-sdl --profile full
cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$work/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$p/Game.csproj" -m:1
check_runtime_path "$work/native"
SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy "$p/bin/Debug/net10.0/Game" >"$work/startup.log" 2>&1 & app=$!
for _ in {1..160}; do grep -Fq 'READY INIT' "$work/startup.log" && break; kill -0 "$app" 2>/dev/null || break; sleep .02; done
cat "$work/startup.log"
grep -Fq 'READY INIT' "$work/startup.log"
if xdotool search --onlyvisible --name '^StartupScaleProbe$' >/dev/null 2>&1; then
    echo "FAIL: the window is visible during initial layout"
    exit 1
fi
id=$(timeout 5 xdotool search --sync --onlyvisible --name '^StartupScaleProbe$' | head -1)
grep -Fq 'READY FINISH 360x240' "$work/startup.log"
xdotool getwindowgeometry --shell "$id" >"$work/geometry"
grep -Fxq WIDTH=360 "$work/geometry"
grep -Fxq HEIGHT=240 "$work/geometry"
echo "PASS startup window first becomes visible at the final client size"
