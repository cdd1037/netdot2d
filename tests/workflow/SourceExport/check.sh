#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
echo "Independent export evidence: $w"
unset GODOT NETDOT2D_GODOT_SRC
check_stage "$w"
project="$w/GodotDemo"
# These scripts exercise native Godot-only APIs in separate comparison tests.
rm -r "$project/scripts/verification"
cli=(dotnet run --project "$root/tools/NetDot2D.Cli" --)
"${cli[@]}" init "$project"
dotnet build "$project/netdot2d" -p:NetDot2DEntryScene=res://scenes/Mainline.tscn -o "$w/game"
if "${cli[@]}" export-source "$project" res://scenes/Mainline.tscn "$w/legacy" >"$w/legacy.log" 2>&1; then
    echo "The old export command is still accepted" >&2; exit 1
else
    test "$?" -eq 2
fi
test ! -e "$project/.godot"
test ! -e "$project/export"
test ! -e "$w/legacy"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$w/game/Game" capture "$w/frame.ppm" >"$w/run.log"
grep -Fxq 'TRACE ready root=32,24 sprite=40,28 step=17 texture=24x18' "$w/run.log"
test -s "$w/frame.ppm"
if grep -q '^TRACE pressed ' "$w/run.log"; then
    echo 'A normal game screenshot pressed the move button.' >&2
    exit 1
fi
grep -Fxq 'AUDIO_TRACE start two sounds and music' "$w/run.log"

cat >"$project/sub.tscn" <<'SCENE'
[gd_scene format=3]
[node name="Child" type="Node2D"]
position=Vector2(2,5)
[node name="Marker" type="Node2D" parent="."]
position=Vector2(1,4)
SCENE
cat >"$project/instances.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="PackedScene" path="res://sub.tscn" id="1"]
[node name="Root" type="Node2D"]
[node name="Child" parent="." instance=ExtResource("1")]
[node name="Marker" parent="Child" index="0"]
position=Vector2(9,8)
SCENE
"${cli[@]}" export "$project" res://instances.tscn -o "$w/instances"
test -s "$w/instances/scene.ndb"
test ! -e "$w/instances/scene.json"
"${cli[@]}" dev pack inspect "$w/instances/scene.ndb" "$w/instances-view.json"
python3 - "$w/instances-view.json" <<'PY'
import json, sys
nodes = json.load(open(sys.argv[1]))["Nodes"]
assert [(n["Name"],n["Parent"],n["Owner"],n["X"],n["Y"]) for n in nodes] == [
    ("Root",-1,-1,0,0), ("Child",0,0,2,5), ("Marker",1,1,9,8)]
PY
printf '\nunsupported_property = true\n' >>"$project/instances.tscn"
if "${cli[@]}" export "$project" res://instances.tscn -o "$w/invalid" >"$w/invalid.log" 2>&1; then
    echo "Unexpected success for unsupported property" >&2; exit 1
fi
grep -Eq 'res://instances.tscn:[0-9]+: .*unsupported property unsupported_property' "$w/invalid.log"
test ! -e "$w/invalid/scene.ndb"
echo "PASS standalone export and playback, inheritance, instances, source assets, generated C# bindings and rejection diagnostics"
