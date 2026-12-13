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
[ext_resource type="Script" path="res://Receiver.cs" id="receiver"]
[node name="Actor" type="Node"]
[node name="Receiver" type="Node" parent="."]
script = ExtResource("receiver")
[node name="Spin" type="SpinBox" parent="."]
step = 0.25
value = 0.75
[connection signal="value_changed" from="Spin" to="Receiver" method="ValueChanged"]
SCENE
cat >"$game/Derived.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="PackedScene" path="res://Actor.tscn" id="actor"]
[ext_resource type="Script" path="res://Replacement.cs" id="replacement"]
[node name="Derived" instance=ExtResource("actor")]
[node name="Receiver" parent="." index="0"]
script = ExtResource("replacement")
[connection signal="value_changed" from="Spin" to="Receiver" method="ValueChanged"]
SCENE
cat >"$game/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="probe"]
[ext_resource type="PackedScene" path="res://Actor.tscn" id="actor"]
[ext_resource type="PackedScene" path="res://Derived.tscn" id="derived"]
[node name="Entry" type="Node"]
script = ExtResource("probe")
[node name="First" parent="." instance=ExtResource("derived")]
[node name="Second" parent="." instance=ExtResource("actor")]
[node name="Toggle" parent="." type="CheckBox"]
[node name="Clock" parent="." type="Timer"]
wait_time = 0.01
one_shot = true
autostart = true
[connection signal="value_changed" from="First/Spin" to="." method="OuterChanged"]
[connection signal="pressed" from="Toggle" to="." method="Pressed"]
[connection signal="toggled" from="Toggle" to="." method="Toggled"]
[connection signal="timeout" from="Clock" to="." method="Completed"]
[editable path="First"]
SCENE
cat >"$game/Receiver.cs" <<'CS'
using Godot;
namespace Example;
public partial class Receiver : Node
{
    public int Calls { get; protected set; }
    public double Value { get; protected set; }
    private void ValueChanged(double value) { Calls++; Value=value; }
}
CS
cat >"$game/Replacement.cs" <<'CS'
using Example;
public partial class Replacement : Receiver
{
    private void ValueChanged(double value) { Calls++; Value=-value; }
}
CS
cat >"$game/Probe.cs" <<'CS'
using Godot;
using Example;
using System;
public partial class Probe : Node
{
    private int _outer;
    private string _buttons="";
    private void OuterChanged(double value) { _outer++; }
    private void Pressed() { _buttons+="P"; }
    private void Toggled(bool on) { _buttons+=on?"T":"F"; }
    private void Completed()
    {
        var firstSpin=GetNode<SpinBox>("First/Spin");
        var secondSpin=GetNode<SpinBox>("Second/Spin");
        var first=GetNode<Replacement>("First/Receiver");
        var second=GetNode<Receiver>("Second/Receiver");
        if (first.Calls!=0 || second.Calls!=0) throw new Exception("initial range setup emitted a bound signal");
        firstSpin.Value=1.25;
        if (first.Calls!=1 || first.Value!=-1.25 || second.Calls!=0 || _outer!=1)
            throw new Exception("overridden connection, instance scope or duplicate suppression failed");
        secondSpin.Value=2.25;
        if (second.Calls!=1 || second.Value!=2.25 || first.Calls!=1 || _outer!=1)
            throw new Exception("instances shared a target");
        first.Free();
        firstSpin.Value=3.25;
        if (first.Calls!=1 || _outer!=2)
            throw new Exception("freeing a target affected the other connection or kept the freed handler active");
        var button=GetNode<CheckBox>("Toggle");
        button.Press();
        button.Press();
        if (_buttons!="TPFP") throw new Exception("pressed/toggled delivery or typed payload was incorrect");
        Console.WriteLine("SCENE SIGNALS SCOPED");
        GetTree()!.Quit();
    }
}
CS
cat >"$game/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$work/native</NetDot2DNativeDir></PropertyGroup>
  <PropertyGroup Condition="'\$(SceneSignalProbeAot)' == 'true'"><PublishAot>true</PublishAot></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$game/Game.csproj" -m:1
check_runtime_path "$work/native"
run_probe() {
    local folder="$1" run="$2"
    SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$folder/Game" capture "$folder/pack.ndpack" "$work/$run.ppm" --probe scenes >"$work/$run.log"
    grep -Fxq 'SCENE SIGNALS SCOPED' "$work/$run.log"
    test -s "$work/$run.ppm"
}
run_probe "$game/bin/Debug/net10.0" jit
if [[ "${NETDOT2D_TEST_AOT:-}" == 1 ]]; then
    dotnet publish "$game/Game.csproj" -m:1 -c Release -r linux-x64 -p:SceneSignalProbeAot=true \
        -p:NetDot2DCli="$root/tools/NetDot2D.Cli/bin/Debug/net10.0/NetDot2D.Cli.dll" -o "$work/aot"
    run_probe "$work/aot" aot
fi

cp "$game/Entry.tscn" "$work/Entry.tscn"
reject() {
    local needle="$1"; shift
    cp "$work/Entry.tscn" "$game/Entry.tscn"
    printf '\n%s\n' "$1" >>"$game/Entry.tscn"
    if dotnet build "$game/Game.csproj" --no-restore -m:1 >"$work/error.log" 2>&1; then
        echo "Expected an error for $1" >&2
        exit 1
    fi
    grep -Fq "$needle" "$work/error.log" || { cat "$work/error.log"; exit 1; }
}
reject 'node path not found: Missing' '[connection signal="timeout" from="Clock" to="Missing" method="Completed"]'
reject 'scene handler Completed requires a C# script on First' '[connection signal="timeout" from="Clock" to="First" method="Completed"]'
reject 'ordinary scene connections without bound or unbound arguments' '[connection signal="timeout" from="Clock" to="." method="Completed" flags=3]'
reject 'MissingHandler' '[connection signal="timeout" from="Clock" to="." method="MissingHandler"]'
echo "PASS authored scene signals, inherited overrides, duplicate handling, instance scope, invalid endpoints and cleanup"
