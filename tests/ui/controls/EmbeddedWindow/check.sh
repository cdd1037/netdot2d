#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET}"
GODOT=$(realpath "$GODOT")
w=$(mktemp -d)
echo "Window evidence: $w"
check_stage "$w"
cp "$root/tests/ui/controls/EmbeddedWindow/Window.tscn" "$w/GodotDemo/WindowProbe.tscn"
check_prepare_author "$w/GodotDemo" "$w/import.log"
check_export "$w/GodotDemo" 30 res://WindowProbe.tscn "$w/pack"
check_pack_inspect "$w/pack/scene.ndb" "$w/scene-view.json"
python3 - "$w/scene-view.json" <<'PY'
import json,sys
with open(sys.argv[1]) as f:
    nodes=json.load(f)["Nodes"]
window=next(n for n in nodes if n["Kind"]=="Window")["Window"]
expected={"Title":"Inventory","X":64,"Y":50,"Width":180,"Height":120,"Visible":False,
    "Borderless":False,"ThemeType":"InventoryWindow"}
assert all(window[key]==value for key,value in expected.items()),window
assert window["TitleFont"]
assert window["Theme"]["Variations"]==[{"Name":"InventoryWindow","Base":"Window"}],window
items={entry["Name"]:entry for entry in window["Theme"]["Items"]}
assert items["title_height"]["Number"]==33 and items["embedded_border"]["Style"]["Expand"][1]==33
assert items["close"]["Kind"]=="icon" and items["close"]["Asset"]
print("PASS Godot Window theme, variation, title font, border and icon export")
PY
check_jit "$w" -p:NetDot2DNodeProfile=scene -p:NetDot2DText=true
mkdir "$w/probe"
cp "$root/tests/ui/controls/EmbeddedWindow/Probe.cs.in" "$w/probe/Program.cs"
cat >"$w/probe/Probe.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><ProjectReference Include="$root/src/Compatibility/NetDot2D.Compatibility.csproj" /></ItemGroup>
</Project>
XML
dotnet run --project "$w/probe/Probe.csproj" -c Release -p:UseSharedCompilation=false
