#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.."; pwd)
source "$root/tests/lib/runtime.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
game="$work/Game"
mkdir -p "$game"
check_build_bridge "$work/native" --embed-sdl --profile full
cat >"$game/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=72
window/size/viewport_height=48
GODOT
cat >"$game/Actor.tscn" <<'SCENE'
[gd_scene format=3]
[node name="Actor" type="Node" groups=["units", "_authored"]]
SCENE
cat >"$game/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://GroupProbe.cs" id="script"]
[ext_resource type="PackedScene" path="res://Actor.tscn" id="actor"]
[node name="GroupProbe" type="Node" groups=["root_group"]]
script = ExtResource("script")
[node name="First" parent="." instance=ExtResource("actor") groups=["local", "units"]]
[node name="Second" parent="." type="Node" groups=["units"]]
SCENE
cat >"$game/GroupProbe.cs" <<'CS'
using Godot;
using System;
using System.Linq;
public partial class GroupProbe:Node
{
    public override void _Ready()
    {
        var tree=GetTree()!;
        var first=GetNode("First");
        var second=GetNode("Second");
        if(tree.GetFirstNodeInGroup("root_group")!=this||!tree.GetNodesInGroup("units").SequenceEqual(new[]{first,second})||
            first.GetGroups().Count!=3||!first.IsInGroup("local")||!first.IsInGroup("_authored")||
            second.GetNode(first.GetPath())!=first||FindChild("Sec?nd")!=second)
            throw new InvalidOperationException("Scene groups or node queries did not survive source export");
        Console.WriteLine("SCENE GROUPS READY");
    }
}
CS
cat >"$game/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$work/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$game/Game.csproj" -m:1
check_runtime_path "$work/native"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$game/bin/Debug/net10.0/Game" capture "$game/bin/Debug/net10.0/pack.ndpack" "$work/frame.ppm" >"$work/run.log"
grep -Fxq 'SCENE GROUPS READY' "$work/run.log"
test -s "$work/frame.ppm"
echo "PASS authored groups through source export, scene instances and player startup"
