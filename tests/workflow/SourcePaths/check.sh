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
cat > "$game/Curve.tres" <<'TRES'
[gd_resource type="Curve2D" format=3]
[resource]
_data = {"points": PackedVector2Array(1, 2, 3, 4, 5, 6, 0, 0, 0, 0, 20, 30)}
point_count = 2
TRES
cat > "$game/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://PathProbe.cs" id="script"]
[ext_resource type="Curve2D" path="res://Curve.tres" id="curve"]
[sub_resource type="Animation" id="move"]
length = 1.0
tracks/0/type = "value"
tracks/0/path = NodePath("Path/Follower:progress")
tracks/0/keys = {"times": PackedFloat32Array(0, 1), "transitions": PackedFloat32Array(1, 1), "update": 0, "values": [0.0, 20.0]}
[sub_resource type="AnimationLibrary" id="lib"]
_data = {&"move": SubResource("move")}
[node name="PathProbe" type="Node2D"]
script = ExtResource("script")
[node name="Path" type="Path2D" parent="."]
curve = ExtResource("curve")
[node name="Follower" type="PathFollow2D" parent="Path"]
progress = 6.0
loop = true
[node name="Another" type="Path2D" parent="."]
curve = ExtResource("curve")
[node name="Player" type="AnimationPlayer" parent="."]
libraries/ = SubResource("lib")
SCENE
cat > "$game/PathProbe.cs" <<'CS'
using Godot;
using System;
public partial class PathProbe:Node2D
{
    public override void _Ready()
    {
        var path=GetNode<Path2D>("Path");
        var f=GetNode<PathFollow2D>("Path/Follower");
        var curve=path.Curve!;
        if(curve!=GetNode<Path2D>("Another").Curve||curve.GetPointIn(0)!=new Vector2(1,2))
            throw new InvalidOperationException("Curve2D import/sharing mismatch");
        if(curve.GetBakedPoints().Length!=8||Math.Abs(curve.GetBakedLength()-28.306308746f)>.001f||
            f.Progress!=6||f.Position.DistanceTo(curve.SampleBaked(6,true))>.001f)
            throw new InvalidOperationException("Curve2D bake or authored progress mismatch");
        f.Progress=-curve.GetBakedLength();
        if(f.Position.DistanceTo(new(20,30))>.001f)
            throw new InvalidOperationException("Exact wrapped endpoint mismatch");
        f.ProgressRatio=.5f;
        f.HOffset=3;f.VOffset=4;
        var pos=f.Position;
        f.Rotates=false;
        if(f.Position.DistanceTo(curve.SampleBaked(f.Progress,true)+new Vector2(3,4))>.001f||f.Position.DistanceTo(pos)<.1f)
            throw new InvalidOperationException("Rotated offsets mismatch");
        var player=GetNode<AnimationPlayer>("Player");
        player.Play("move");
        player.Seek(.5,true);
        player.Pause();
        if(Math.Abs(f.Progress-10)>.001f)throw new InvalidOperationException("Progress track mismatch");
        var before=f.Position;
        curve.SetPointPosition(0,new(10,12));
        if(before.DistanceTo(f.Position)<.01f)throw new InvalidOperationException("Curve cache was not invalidated");
        var tween=CreateTween();
        tween.TweenProperty(f,"v_offset",8f,1);
        Console.WriteLine("SOURCE PATH READY");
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
grep -Fxq 'SOURCE PATH READY' "$work/run.log"
if [[ -n "${GODOT:-}" ]]; then
    cat > "$game/Reference.gd" <<'GD'
extends Node2D
func _ready():
    var path = $Path
    var f = $Path/Follower
    var curve = path.curve
    assert(curve == $Another.curve)
    assert(curve.get_point_in(0) == Vector2(1, 2))
    assert(curve.get_baked_points().size() == 8)
    assert(is_equal_approx(curve.get_baked_length(), 28.306308746))
    assert(f.progress == 6 and f.position.distance_to(curve.sample_baked(6, true)) < 0.001)
    f.progress = -curve.get_baked_length()
    assert(f.position.distance_to(Vector2(20, 30)) < 0.001)
    f.progress_ratio = 0.5
    f.h_offset = 3
    f.v_offset = 4
    var pos = f.position
    f.rotates = false
    assert(f.position.distance_to(curve.sample_baked(f.progress, true) + Vector2(3, 4)) < 0.001)
    assert(f.position.distance_to(pos) > 0.1)
    $Player.play("move")
    $Player.seek(0.5, true)
    assert(is_equal_approx(f.progress, 10))
    print("SOURCE PATH READY")
GD
    sed -i 's@res://PathProbe.cs@res://Reference.gd@' "$game/Entry.tscn"
    check_import "$game" "$work/import.log"
    timeout 25 "$GODOT" --headless --path "$game" res://Entry.tscn --quit-after 3 >"$work/reference.log" 2>&1
    grep -Fxq 'SOURCE PATH READY' "$work/reference.log" || { cat "$work/reference.log" >&2; exit 1; }
fi
echo 'PASS source Curve2D, Path2D and PathFollow2D, baked sampling and progress animation'
