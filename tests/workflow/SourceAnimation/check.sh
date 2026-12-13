#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
game="$work/Game"
mkdir -p "$game"
check_build_bridge "$work/native" --embed-sdl --profile full
cat > "$game/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=72
window/size/viewport_height=48
GODOT
cat > "$game/Atlas.svg" <<'SVG'
<svg xmlns="http://www.w3.org/2000/svg" width="16" height="8"><rect width="8" height="8" fill="red"/><rect x="8" width="8" height="8" fill="lime"/></svg>
SVG
cat > "$game/Frames.tres" <<'TRES'
[gd_resource type="SpriteFrames" format=3]
[ext_resource type="Texture2D" path="res://Atlas.svg" id="atlas"]
[sub_resource type="AtlasTexture" id="left"]
atlas = ExtResource("atlas")
region = Rect2(0, 0, 8, 8)
[sub_resource type="AtlasTexture" id="right"]
atlas = ExtResource("atlas")
region = Rect2(8, 0, 8, 8)
filter_clip = true
[resource]
animations = [{
"frames": [{"duration": 1.0, "texture": SubResource("left")}, {"duration": 2.0, "texture": SubResource("right")}],
"loop": 2,
"name": &"idle",
"speed": 4.0
}]
TRES
cp "$game/Frames.tres" "$game/Independent.tres"
cat > "$game/Library.tres" <<'TRES'
[gd_resource type="AnimationLibrary" format=3]
[sub_resource type="Animation" id="move"]
length = 1.0
tracks/0/type = "value"
tracks/0/path = NodePath("First:position")
tracks/0/keys = {"times": PackedFloat32Array(0, 1), "transitions": PackedFloat32Array(1, 1), "update": 0, "values": [Vector2(12, 12), Vector2(32, 12)]}
tracks/1/type = "value"
tracks/1/path = NodePath("Second:visible")
tracks/1/keys = {"times": PackedFloat32Array(0, 0.5), "transitions": PackedFloat32Array(1, 1), "update": 1, "values": [true, false]}
[resource]
_data = {&"move": SubResource("move")}
TRES
cat > "$game/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://AnimationProbe.cs" id="script"]
[ext_resource type="SpriteFrames" path="res://Frames.tres" id="frames"]
[ext_resource type="SpriteFrames" path="res://Independent.tres" id="independent"]
[ext_resource type="AnimationLibrary" path="res://Library.tres" id="library"]
[node name="AnimationProbe" type="Node2D"]
script = ExtResource("script")
[node name="First" type="AnimatedSprite2D" parent="."]
sprite_frames = ExtResource("frames")
animation = &"idle"
autoplay = "idle"
centered = false
[node name="Second" type="AnimatedSprite2D" parent="."]
sprite_frames = ExtResource("frames")
animation = &"idle"
position = Vector2(40, 12)
[node name="Third" type="AnimatedSprite2D" parent="."]
sprite_frames = ExtResource("independent")
animation = &"idle"
visible = false
[node name="Player" type="AnimationPlayer" parent="."]
libraries/ = ExtResource("library")
SCENE
cat > "$game/AnimationProbe.cs" <<'CS'
using Godot;
using System;
public partial class AnimationProbe:Node2D
{
    public override void _Ready()
    {
        var a=GetNode<AnimatedSprite2D>("First");
        var b=GetNode<AnimatedSprite2D>("Second");
        var c=GetNode<AnimatedSprite2D>("Third");
        var player=GetNode<AnimationPlayer>("Player");
        var frames=a.SpriteFrames!;
        if(frames!=b.SpriteFrames||frames==c.SpriteFrames||
            frames.GetFrameDuration("idle",1)!=2||
            frames.GetFrameTexture("idle",1) is not AtlasTexture atlas||
            atlas.Region.Position.X!=8||!atlas.FilterClip)
            throw new InvalidOperationException("Animation frame import or identity mismatch");
        frames.SetAnimationSpeed("idle",8);
        if(b.SpriteFrames!.GetAnimationSpeed("idle")!=8||c.SpriteFrames!.GetAnimationSpeed("idle")!=4)
            throw new InvalidOperationException("Animation sharing mismatch");
        a.Pause();
        a.Frame=1;
        if(player.GetAnimationLibrary("")!=ResourceLoader.Load<AnimationLibrary>("res://Library.tres"))
            throw new InvalidOperationException("AnimationLibrary resource identity mismatch");
        player.Play("move");
        player.Seek(.5,true);
        if(Math.Abs(a.Position.X-22)>.01||b.Visible)
            throw new InvalidOperationException("Animation track evaluation mismatch");
        player.Pause();
        Console.WriteLine("SOURCE ANIMATION READY");
    }
}
CS
cat > "$game/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$work/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$game/Game.csproj" -m:1
check_runtime_path "$work/native"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$game/bin/Debug/net10.0/Game" capture "$game/bin/Debug/net10.0/pack.ndpack" "$work/frame.ppm" >"$work/run.log"
grep -Fxq 'SOURCE ANIMATION READY' "$work/run.log"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$work/frame.ppm" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
p = ppm_pixels(Path(sys.argv[1]), 72, 48)
assert p(25, 15) == (0, 255, 0), p(25, 15)
PY
if [[ -n "${GODOT:-}" ]]; then
    cat > "$game/Reference.gd" <<'GD'
extends Node2D
func _ready():
    var a = $First
    var b = $Second
    var c = $Third
    var frames = a.sprite_frames
    var player = $Player
    assert(frames == b.sprite_frames and frames != c.sprite_frames)
    assert(frames.get_animation_loop_mode("idle") == 2)
    assert(frames.get_frame_duration("idle", 1) == 2)
    assert(frames.get_frame_texture("idle", 1).region.position.x == 8)
    frames.set_animation_speed("idle", 8)
    assert(b.sprite_frames.get_animation_speed("idle") == 8)
    assert(c.sprite_frames.get_animation_speed("idle") == 4)
    assert(player.get_animation_library("") == load("res://Library.tres"))
    player.play("move")
    player.seek(0.5, true)
    assert(is_equal_approx(a.position.x, 22) and not b.visible)
    print("SOURCE ANIMATION READY")
GD
    sed -i 's@res://AnimationProbe.cs@res://Reference.gd@' "$game/Entry.tscn"
    check_import "$game" "$work/import.log"
    timeout 25 "$GODOT" --headless --path "$game" res://Entry.tscn --quit-after 3 >"$work/reference.log" 2>&1
    grep -Fxq 'SOURCE ANIMATION READY' "$work/reference.log" || { cat "$work/reference.log" >&2; exit 1; }
    sed -i 's@res://Reference.gd@res://AnimationProbe.cs@' "$game/Entry.tscn"
fi
sed -i '/tracks\/0\/type/a tracks/0/interp = 2' "$game/Library.tres"
if dotnet build "$game/Game.csproj" -m:1 >"$work/rebuild.log" 2>&1; then
    echo 'Expected unsupported cubic interpolation to fail on tracked resource edit' >&2
    exit 1
fi
grep -q 'Library.tres:.*unsupported animation mode' "$work/rebuild.log"
echo 'PASS source sprite-frame and animation-player import, rendering and resource invalidation'
