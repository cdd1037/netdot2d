#!/usr/bin/env bash
# Opt-in acceptance on an isolated X11 display with an EWMH window manager.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
: "${DISPLAY:?Start an isolated X11 desktop with an EWMH window manager.}"
: "${NETDOT2D_TEST_BRIDGE_DIR:?Point to a rebuilt Linux native bridge.}"
w=$(mktemp -d)
app= other=
trap 'status=$?; if [[ "$status" != 0 && -f "$w/run.log" ]]; then cat "$w/run.log" >&2; fi; kill ${app:-} ${other:-} 2>/dev/null || true; rm -rf "$w"' EXIT
cp "$here/Probe.cs" "$w/"
cat >"$w/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=600
window/size/viewport_height=400
GODOT
cat >"$w/Main.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="1"]
[node name="Root" type="Control"]
script = ExtResource("1")
SCENE
cat >"$w/Game.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
 <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$NETDOT2D_TEST_BRIDGE_DIR</NetDot2DNativeDir></PropertyGroup>
 <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
PROJECT
dotnet build "$w/Game.csproj" -c Release -m:1 -p:UseSharedCompilation=false
window(){ timeout 5 xdotool search --sync --onlyvisible --name "^$1\$" | head -1; }
click(){
    timeout 5 xdotool windowfocus "$1" mousemove --window "$1" 45 40
    sleep .15
    timeout 5 xdotool click 1
}
wait_log(){
    for _ in {1..60}; do
        grep -Fq "$1" "$w/run.log" && return 0
        kill -0 "$app" 2>/dev/null || break
        sleep .05
    done
    return 1
}
focus_is(){
    for _ in {1..60}; do
        [[ $(xdotool getwindowfocus 2>/dev/null || true) == "$1" ]] && return 0
        kill -0 "$app" 2>/dev/null || break
        sleep .05
    done
    cat "$w/run.log"
    echo "Expected focus $1, found $(xdotool getwindowfocus 2>/dev/null || echo none)" >&2
    return 1
}
for mode in hide free nested branch away overlay; do
    rm -f "$w/close"
    FOCUS_RETURN_MODE="$mode" FOCUS_RETURN_CLOSE="$w/close" SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy \
        dotnet "$w/bin/Release/net10.0/Game.dll" >"$w/run.log" 2>&1 & app=$!
    wait_log "FOCUS READY"
    main=$(window FocusReturnRoot)
    child=$(window FocusReturnChild)
    case "$mode" in
        hide|free|overlay) click "$child"; expected=$main;;
        nested|branch) click "$child"; wait_log "FOCUS NESTED"; confirmation=$(window FocusReturnNested); click "$confirmation"
            if [[ "$mode" == nested ]]; then expected=$child; else expected=$main; fi;;
        away)
            xmessage -title FocusReturnOther -geometry 100x80+850+650 other >"$w/other.log" 2>&1 & other=$!
            expected=$(window FocusReturnOther)
            timeout 5 xdotool windowfocus --sync "$expected"
            touch "$w/close"
            wait_log "FOCUS CLOSING"
            # Allow pending focus events to arrive before checking for theft.
            sleep .2;;
    esac
    wait_log "FOCUS CLOSING"
    focus_is "$expected"
    echo "PASS native focus return: $mode"
    kill "$app"; wait "$app" 2>/dev/null || true; app=
    if [[ -n "$other" ]]; then kill "$other"; wait "$other" 2>/dev/null || true; other=; fi
done
