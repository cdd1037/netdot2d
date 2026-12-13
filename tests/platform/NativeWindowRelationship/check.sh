#!/usr/bin/env bash
# Opt-in native relationship regression on an isolated X11 desktop (EWMH window manager optional).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
: "${DISPLAY:?Start an isolated X11 desktop (EWMH window manager optional).}"
: "${NETDOT2D_TEST_BRIDGE_DIR:?Point to a rebuilt Linux native bridge.}"
work=$(mktemp -d)
app=
trap 'status=$?; if [[ "$status" != 0 && -f "$work/run.log" ]]; then cat "$work/run.log" >&2; fi; if [[ -n "$app" ]]; then kill "$app" 2>/dev/null || true; fi; rm -rf "$work"' EXIT
cp "$here/Probe.cs" "$work/RelationshipProbe.cs"
cat >"$work/project.godot" <<'GODOT'
config_version=5
[application]
config/name="RelationshipRoot"
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=400
window/size/viewport_height=260
GODOT
cat >"$work/Main.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://RelationshipProbe.cs" id="1"]
[node name="Main" type="Control"]
script=ExtResource("1")
SCENE
cat >"$work/Game.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$NETDOT2D_TEST_BRIDGE_DIR</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
PROJECT
dotnet build "$work/Game.csproj" -c Release -m:1
export NETDOT2D_RELATIONSHIP_COMMAND="$work/phase" SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy
dotnet "$work/bin/Release/net10.0/Game.dll" >"$work/run.log" 2>&1 & app=$!
wait_for(){
    for _ in {1..80}; do
        "$@" && return 0
        kill -0 "$app" 2>/dev/null || break
        sleep .05
    done
    echo "Timed out: $*" >&2
    return 1
}
phase(){
    touch "$work/phase$1"
    wait_for grep -Fxq "RELATIONSHIP $1" "$work/run.log"
}
wait_for grep -Fxq 'RELATIONSHIP 0' "$work/run.log"
main=$(timeout 6 xdotool search --sync --onlyvisible --name '^RelationshipRoot$' | head -1)
child=$(timeout 6 xdotool search --sync --onlyvisible --name '^RelationshipChild$' | head -1)
owner=$(printf '0x%x' "$main")
is_transient(){ xprop -id "$child" WM_TRANSIENT_FOR | grep -Fq "window id # $owner"; }
is_independent(){ ! is_transient; }
# The native WM owns this hint after map. A bare X server or a WM without
# _NET_WM_STATE_MODAL still exercises the engine gate and WM_TRANSIENT_FOR.
has_modal_hint=false
if xprop -root _NET_SUPPORTED | grep -Fq _NET_WM_STATE_MODAL; then has_modal_hint=true; fi
is_modal(){ xprop -id "$child" _NET_WM_STATE | grep -Fq _NET_WM_STATE_MODAL; }
is_not_modal(){ ! is_modal; }
wait_for is_independent
phase 1
wait_for is_transient
if "$has_modal_hint"; then wait_for is_modal; fi
phase 2
wait_for is_transient
if "$has_modal_hint"; then wait_for is_not_modal; fi
phase 3
phase 4
wait_for is_transient
if "$has_modal_hint"; then wait_for is_modal; fi
phase 5
wait_for is_independent
if "$has_modal_hint"; then wait_for is_not_modal; fi
phase 6
phase 7
wait "$app"
app=
echo 'PASS native child ownership, modal toggles, reopen, and nested owner scope'
