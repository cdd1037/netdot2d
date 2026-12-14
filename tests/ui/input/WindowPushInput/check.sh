#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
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
[input]
ui_accept={
"deadzone": 0.5,
"events": [Object(InputEventKey,"keycode":90), Object(InputEventKey,"keycode":4194309)]
}
ui_focus_next={
"deadzone": 0.5,
"events": [Object(InputEventKey,"keycode":4194335)]
}
ui_cancel={
"deadzone": 0.5,
"events": [Object(InputEventKey,"keycode":88)]
}
ui_down={
"deadzone": 0.5,
"events": [Object(InputEventKey,"keycode":89)]
}
GODOT
cat > "$w/Main.tscn" <<'SCENE'
[gd_scene load_steps=2 format=3]

[ext_resource type="Script" path="res://Main.cs" id="1"]

[node name="Main" type="Control"]
script = ExtResource("1")
mouse_filter = 2

[node name="Box" type="ColorRect" parent="."]
offset_left = 3.0
offset_top = 6.0
offset_right = 150.0
offset_bottom = 100.0
mouse_filter = 0
SCENE
cp "$root/tests/ui/input/WindowPushInput/Probe.cs.in" "$w/Main.cs"
props=()
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR")
fi
dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false "${props[@]}"
out="$w/bin/Debug/net10.0"
if [[ "${1:-}" == --live ]]; then
    SDL_AUDIODRIVER=dummy "$out/Game" | tee "$w/run.log"
    grep -Fxq PUSH_INPUT_NATIVE_CANCEL_OK "$w/run.log"
else
    SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$out/Game" capture "$out/pack.ndpack" "$w/frame.ppm" | tee "$w/run.log"
fi
grep -Fxq PUSH_INPUT_HOVER_OK "$w/run.log"
grep -Fxq PUSH_INPUT_WINDOW_VISIBILITY_OK "$w/run.log"
grep -Fxq PUSH_INPUT_GESTURE_CANCEL_OK "$w/run.log"
grep -Fxq PUSH_INPUT_SUBVIEW_CANCEL_OK "$w/run.log"
grep -Fxq PUSH_INPUT_CUSTOM_ACTIONS_OK "$w/run.log"
grep -Fxq PUSH_INPUT_SPLIT_RELEASE_OK "$w/run.log"
grep -Fxq PUSH_INPUT_MODAL_ACTIONS_OK "$w/run.log"
