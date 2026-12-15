#!/usr/bin/env bash
set -euo pipefail
root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
project="$w/My Godot Game"
mkdir -p "$project/scenes" "$project/code" "$project/.godot/mono" "$project/obj" "$project/bin" "$project/excluded/addon"
touch "$project/excluded/.gdignore"
cat >"$project/project.godot" <<'GODOT'
config_version=5
[application]
config/name="Project build probe"
run/main_scene="uid://bprojectbuild"
GODOT
cat >"$project/scenes/Entry.tscn" <<'SCENE'
[gd_scene load_steps=2 format=3 uid="uid://bprojectbuild"]

[ext_resource type="Script" path="res://code/Entry.cs" id="1"]

[node name="Entry" type="Node2D"]
script = ExtResource("1")
SCENE
cat >"$project/code/Entry.cs" <<'CS'
using Godot;

namespace ExternalGame;

public partial class Entry : Node2D
{
    [Signal] public delegate void LoadedEventHandler();

    public override void _Ready()
    {
        Loaded += () => GD.Print(Helper.Message);
        EmitSignal(SignalName.Loaded);
    }
}
CS
printf 'namespace ExternalGame; internal static class Helper { public const string Message = "PROJECT_BUILD_READY"; }\n' >"$project/code/Helper.cs"
for directory in .godot/mono obj bin excluded/addon; do
    printf '#error generated sources must not be compiled\n' >"$project/$directory/Generated.cs"
done
cp "$project/scenes/Entry.tscn" "$project/.godot/Hidden.tscn"
printf '<Project><Target Name="MustNotRun" BeforeTargets="Build"><Error Text="Godot project must not be executed" /></Target></Project>\n' >"$project/Game.csproj"
dotnet build "$root/tools/NetDot2D.Cli" -m:1 -p:UseSharedCompilation=false --artifacts-path "$w/cli"
cli=(dotnet "$w/cli/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll")
"${cli[@]}" export "$project" -o "$w/export"
"${cli[@]}" dev pack inspect "$w/export/scene.ndb" "$w/pack.json"
grep -Fq '"EntryScene": "res://scenes/Entry.tscn"' "$w/pack.json"
cp "$project/scenes/Entry.tscn" "$project/scenes/Duplicate.tscn"
if "${cli[@]}" export "$project" -o "$w/duplicate" >"$w/error" 2>&1; then exit 1; fi
grep -Fq 'uid://bprojectbuild matches' "$w/error"
test ! -e "$w/duplicate"
"${cli[@]}" export "$project" res://scenes/Entry.tscn -o "$w/explicit"
rm "$project/scenes/Duplicate.tscn"
sed -i 's@uid://bprojectbuild@uid://missing@' "$project/project.godot"
if "${cli[@]}" export "$project" -o "$w/missing" >"$w/error" 2>&1; then exit 1; fi
grep -Fq 'no .tscn found for uid://missing' "$w/error"
sed -i 's@uid://missing@res://scenes/Entry.tscn@' "$project/project.godot"
"${cli[@]}" export "$project" -o "$w/res-path"
cmp "$w/export/scene.ndb" "$w/res-path/scene.ndb"
sed -i 's@res://scenes/Entry.tscn@uid://bprojectbuild@' "$project/project.godot"
"${cli[@]}" init "$project"
dotnet build "$project/netdot2d" -o "$w/game"
test ! -e "$w/game/pack"
test ! -e "$w/game/NetDot2D.SourceGenerators.dll"
test ! -e "$w/game/NetDot2D.Cli.dll"
test ! -e "$w/game/NetDot2D.Runtime.deps.json"
test -s "$w/game/NetDot2D.Contract.dll"
"${cli[@]}" dev pack inspect "$w/game/pack.ndpack" "$w/built-pack.json"
grep -Fq '"EntryScene": "res://scenes/Entry.tscn"' "$w/built-pack.json"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$w/game/Game" capture "$w/frame.ppm" >"$w/run.log"
grep -Fxq PROJECT_BUILD_READY "$w/run.log"
test -s "$w/frame.ppm"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project "$project/netdot2d" -- capture "$w/run.ppm"
cmp "$w/frame.ppm" "$w/run.ppm"
echo 'PASS build from project.godot, source compilation, signals, UID and scene override'
