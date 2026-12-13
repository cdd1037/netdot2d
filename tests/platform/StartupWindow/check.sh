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
config/name="瓦岗：启动窗口 / 测试"
config/version="1.2.3"
config/use_custom_user_dir=true
config/custom_user_dir_name="startup-probe-saves"
run/main_scene="res://Entry.tscn"
boot_splash/bg_color=Color(0.2, 0.4, 0.6, 1)
boot_splash/show_image=false
[display]
window/size/viewport_width=120
window/size/viewport_height=82
window/size/window_width_override=180
window/size/window_height_override=123
window/size/resizable=false
window/stretch/mode="canvas_items"
window/stretch/aspect="ignore"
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
STARTUP_PROBE_DIR="$work" SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy "$p/bin/Debug/net10.0/Game" >"$work/startup.log" 2>&1 & app=$!
wait_for(){
    for _ in {1..120}; do
        if "$@"; then return 0; fi
        kill -0 "$app" 2>/dev/null || break
        sleep .03
    done
    cat "$work/startup.log"
    echo "Timed out: $*" >&2
    return 1
}
pixel_is(){
    local x=$1 y=$2 expected=$3
    [[ $(import -window "$id" -crop "1x1+$x+$y" -format '%[pixel:p{0,0}]' info: 2>/dev/null) == "$expected" ]]
}
geometry_is(){
    xdotool getwindowgeometry --shell "$id" >"$work/geometry"
    grep -Fxq "WIDTH=$1" "$work/geometry" && grep -Fxq "HEIGHT=$2" "$work/geometry"
}
wait_for grep -Fq 'READY INIT' "$work/startup.log"
id=$(xdotool search --onlyvisible --pid "$app" | head -1)
[[ $(xdotool getwindowname "$id") == "瓦岗：启动窗口 / 测试" ]]
geometry_is 180 123
xprop -id "$id" WM_NORMAL_HINTS >"$work/initial-hints"
grep -Eq 'minimum size: 180 by 123' "$work/initial-hints"
grep -Eq 'maximum size: 180 by 123' "$work/initial-hints"
wait_for pixel_is 20 20 'srgb(51,102,153)'
echo "PASS native startup uses the Unicode project name, independent window size and fixed-size flag"
touch "$work/resize"
wait_for grep -Fq 'READY RESIZED 360x240' "$work/startup.log"
wait_for geometry_is 360 240
[[ $(xdotool getwindowname "$id") == StartupScaleProbe ]]
wait_for pixel_is 300 200 'srgb(51,102,153)'
touch "$work/render"
wait_for pixel_is 300 200 'srgb(0,255,0)'
echo "PASS visible startup background at initial size and after resize, then game content"
child=$(xdotool search --onlyvisible --name '^StartupScaleChild$' | head -1)

# Exercise the ordinary event pump through successive X11 resize requests.
# A manual border drag on Windows additionally exercises its modal event loop.
for geometry in '390 250' '450 290'; do
    read -r width height <<<"$geometry"
    xdotool windowsize "$id" "$width" "$height"
    wait_for grep -Fxq "LIVE FRAME ${width}x${height}" "$work/startup.log"
    wait_for pixel_is 300 200 'srgb(255,255,0)'
    xdotool getwindowgeometry --shell "$child" >"$work/child-geometry"
    grep -Fxq "WIDTH=$((width*80/120))" "$work/child-geometry"
done
echo "PASS processing and rendered frames continue at intermediate live window sizes"
echo "PASS an open native child follows the root stretch signal without changing the logical canvas"

touch "$work/scale-in-child"
wait_for grep -Fxq "SCALED IN CHILD DRAW" "$work/startup.log"
id=$child
wait_for pixel_is 15 15 'srgb(255,0,255)'
echo "PASS changing the root scale from a child draw does not corrupt the child canvas"
