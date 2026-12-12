#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")"; pwd)
root=$(cd "$here/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
: "${DISPLAY:?Use an isolated X11 display (for example xvfb-run -a)}"
work=$(mktemp -d)
app=
cleanup(){
    if [ -n "$app" ]; then kill "$app" 2>/dev/null || true; wait "$app" 2>/dev/null || true; fi
    if [[ ${1:-0} != 0 ]]; then cat "$work/"*.log >&2 || true; fi
    rm -rf "$work"
}
trap 'cleanup "$?"' EXIT
p="$work/Game"; mkdir -p "$p"
cp "$here/Probe.cs.in" "$p/BehaviorProbe.cs"
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=240
window/size/viewport_height=140
[gui]
timers/tooltip_delay_sec=0.15
theme/custom_font="res://font.ttf"
GODOT
cp "$root/samples/assets/NetDot2D-CJK-Test.ttf" "$p/font.ttf"
check_scene "$p/Entry.tscn" res://BehaviorProbe.cs Entry Node
check_build_bridge "$work/native" --embed-sdl --profile full
cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$work/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$p/Game.csproj" -m:1
check_runtime_path "$work/native"
export BEHAVIOR_WORK="$work" SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy
python3 - "$work/clip.wav" <<'PY'
import sys,wave
with wave.open(sys.argv[1],"wb") as out:
    out.setparams((1,2,48000,0,"NONE",""))
    out.writeframes(b"\0\x08"*19200)
PY
BEHAVIOR_AUDIO=1 timeout 12 "$p/bin/Debug/net10.0/Game" >"$work/audio.log" 2>&1
grep -Fxq 'AUDIO FINISHED paused=False' "$work/audio.log"
echo "PASS a real dummy-device voice does not finish before the scene resumes"
"$p/bin/Debug/net10.0/Game" >"$work/windows.log" 2>&1 & app=$!
wait_for(){
    for _ in {1..150}; do
        "$@" && return 0
        kill -0 "$app" 2>/dev/null || break
        sleep .03
    done
    echo "Timed out: $*" >&2; return 1
}
wait_for grep -Fxq 'WINDOWS READY' "$work/windows.log"
magenta_at(){
    [[ $(import -window "$1" -crop "1x1+$2+$3" -format '%[pixel:p{0,0}]' info: 2>/dev/null) == 'srgb(255,0,255)' ]]
}
tip(){
    local title=$1 tag=$2 x=$3 y=$4
    local id
    id=$(xdotool search --onlyvisible --name "^$title$" | head -1)
    xdotool windowfocus --sync "$id" mousemove --sync --window "$id" "$x" "$y"
    wait_for grep -Fxq "TIP $tag" "$work/windows.log"
    wait_for magenta_at "$id" "$((x+22))" "$((y+22))"
}
root_id=$(xdotool search --onlyvisible --name '^BehaviorRoot$' | head -1)
subview_painted(){
    [[ $(import -window "$root_id" -crop '1x1+168+35' -format '%[pixel:p{0,0}]' info: 2>/dev/null) == 'srgb(64,102,64)' ]]
}
wait_for subview_painted
xdotool windowfocus --sync "$root_id" mousemove --sync --window "$root_id" 96 24
themed_tip(){
    [[ $(import -window "$root_id" -crop '1x1+110+44' -format '%[pixel:p{0,0}]' info: 2>/dev/null) == 'srgb(255,255,225)' ]]
}
wait_for themed_tip
tip BehaviorRoot root 35 24
tip BehaviorRoot subview 165 28
tip BehaviorChild child 35 24
tip BehaviorNested nested 35 24
child_id=$(xdotool search --onlyvisible --name '^BehaviorChild$' | head -1)
hidden_tip_pixel(){
    import -window "$child_id" -crop '1x1+115+42' -format '%[pixel:p{0,0}]' info: 2>/dev/null
}
before=$(hidden_tip_pixel)
xdotool windowfocus --sync "$child_id" mousemove --sync --window "$child_id" 101 21
wait_for grep -Fxq 'HIDDEN TIP REQUEST' "$work/windows.log"
sleep .25
[[ $(hidden_tip_pixel) == "$before" ]]
[[ $(grep -Fxc 'HIDDEN TIP REQUEST' "$work/windows.log") == 1 ]]
touch "$work/resize"
wait_for grep -Fxq 'LARGE WINDOWS OK' "$work/windows.log"
wait_for grep -Fxq 'SURFACES REPLACED' "$work/windows.log"
wait_for grep -Fxq 'WINDOW LAYOUT ISOLATED' "$work/windows.log"
wait "$app"; app=
echo "PASS tooltips in root, SubViewport and nested native windows; large desktop windows keep the right viewport"
