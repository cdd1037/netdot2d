#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")"; pwd)
root=$(cd "$here/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
: "${DISPLAY:?Use an isolated X11 display (for example xvfb-run -a)}"
w=$(mktemp -d)
app=
cleanup(){
    if [ -n "$app" ]; then kill "$app" 2>/dev/null || true; wait "$app" 2>/dev/null || true; fi
    if [ "${1:-0}" != 0 ]; then cat "$w/"*.log >&2 || true; fi
    rm -rf "$w"
}
trap 'cleanup "$?"' EXIT
p="$w/game"; mkdir "$p"
cp "$here/Probe.cs.in" "$p/CursorProbe.cs"
check_scene "$p/Entry.tscn" res://CursorProbe.cs Entry Node
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=240
window/size/viewport_height=140
window/subwindows/embed_subwindows=false
GODOT
check_build_bridge "$w/native" --embed-sdl --profile full
cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$w/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$p/Game.csproj" -m:1 -p:UseSharedCompilation=false >"$w/build.log"
check_runtime_path "$w/native"
SDL_VIDEODRIVER=x11 SDL_AUDIODRIVER=dummy dotnet "$p/bin/Debug/net10.0/Game.dll" >"$w/game.log" 2>&1 &
app=$!
for _ in {1..100}; do
    grep -Fxq 'CURSOR READY' "$w/game.log" && break
    kill -0 "$app"
    sleep .03
done
grep -Fxq 'CURSOR READY' "$w/game.log"
root_id=$(xdotool search --onlyvisible --name '^NDCursorRoot$' | head -1)
child_id=$(xdotool search --onlyvisible --name '^NDCursorChild$' | head -1)
xdotool windowmove "$root_id" 20 20
xdotool windowmove "$child_id" 550 80
cursor_at() {
    xdotool mousemove --sync --window "$1" 34 35
    sleep .2
    python3 "$here/cursor.py"
}
root_cursor=$(cursor_at "$root_id")
child_cursor=$(cursor_at "$child_id")
returned_cursor=$(cursor_at "$root_id")
test "$root_cursor" != "$child_cursor"
test "$returned_cursor" = "$root_cursor"
echo 'PASS returning to the main window restores its hardware cursor'
