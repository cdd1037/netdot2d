#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../../.." && pwd)"
w="$(mktemp -d)"
app=
trap 'if [[ -n "$app" ]]; then kill "$app" 2>/dev/null || true; fi; rm -rf "$w"' EXIT
: "${DISPLAY:?Isolated X11 DISPLAY}"
cat > "$w/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props"/>
</Project>
XML
cat > "$w/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=320
window/size/viewport_height=200
GODOT
cat > "$w/Main.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Main.cs" id="1"]
[node name="Main" type="Control"]
script = ExtResource("1")
mouse_filter = 2
SCENE
cp "$here/Probe.cs.in" "$w/Main.cs"
props=()
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR"); fi
dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false "${props[@]}"
out="$w/bin/Debug/net10.0"
SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy "$out/Game" >"$w/run.log" 2>&1 & app=$!
if ! id=$(timeout 12 xdotool search --sync --onlyvisible --name '^RangeTheme$' | head -1); then cat "$w/run.log"; exit 1; fi
x=22 y=82
pixel() { import -window "$id" -crop "1x1+$x+$y" -format '%[pixel:p{0,0}]' info: 2>/dev/null; }
wait_pixel()
{
    for _ in {1..50}; do [[ $(pixel || true) == "$1" ]] && return; sleep .05; done
    echo "Expected $1, got $(pixel || true)" >&2
    cat "$w/run.log"; return 1
}
xdotool windowfocus --sync "$id" mousemove --sync --window "$id" 260 170
wait_pixel 'srgb(255,0,0)'
xdotool mousemove --sync --window "$id" 22 82
wait_pixel 'srgb(0,255,0)'
xdotool mousedown 1
wait_pixel 'srgb(0,0,255)'
xdotool mousemove --sync --window "$id" 260 170
wait_pixel 'srgb(0,0,255)'
xdotool mouseup 1
wait_pixel 'srgb(255,0,0)'
grep -Fxq 'RANGE_THEME READY' "$w/run.log"
grep -Fxq 'RANGE_THEME ARROW 37' "$w/run.log"
for _ in {1..50}; do
    grep -q '^RANGE_THEME EMBEDDED ' "$w/run.log" && break
    sleep .05
done
read -r x y < <(awk '/^RANGE_THEME EMBEDDED /{print $3,$4; exit}' "$w/run.log")
wait_pixel 'srgb(255,0,0)'
xdotool mousemove --sync --window "$id" "$x" "$y"
wait_pixel 'srgb(0,255,0)'
xdotool mousedown 1
wait_pixel 'srgb(0,0,255)'
xdotool mouseup 1
wait_pixel 'srgb(0,255,0)'
grep -Fxq 'RANGE_THEME EMBEDDED_ARROW 37' "$w/run.log"
echo 'PASS X11 standalone and embedded scrollbar arrows; scaled slider pointer coordinates'
