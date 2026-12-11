#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET}"
"$GODOT" --version | grep -Eq '^4\.8\.stable\.mono\.'
w="$(mktemp -d)"
echo "Godot 4.8 round-trip evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
mkdir "$project/Probe"
cp "$here/Probe.cs.in" "$project/Probe/Version48Probe.cs"
cp "$here/Version48.tscn" "$project/"
sed -i '/^\[display\]$/a window/size/enable_toggle_fullscreen_shortcut=false' "$project/project.godot"
cat >> "$project/project.godot" <<'SETTINGS'

ui_toggle_fullscreen={
"deadzone": 0.5,
"events": [Object(InputEventKey,"shift_pressed":true,"keycode":4194336)]
}
SETTINGS
cat > "$project/resave.gd" <<'SCRIPT'
extends SceneTree

func _initialize():
    var scene := load("res://Version48.tscn") as PackedScene
    if scene == null:
        quit(1)
        return
    quit(ResourceSaver.save(scene, "res://Saved48.tscn"))
SCRIPT
dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
check_import "$project" "$w/import.log"
timeout 25 "$GODOT" --headless --path "$project" --script "$project/resave.gd" >"$w/resave.log" 2>&1
test -s "$project/Saved48.tscn"
timeout 25 "$GODOT" --headless --path "$project" res://Saved48.tscn --quit-after 3 >"$w/godot.log" 2>&1
check_build_bridge "$w"
dotnet run --project "$root/tools/NetDot2D.Cli" -- export "$project" res://Saved48.tscn -o "$w/pack" --bridge "$w/libnetdot2d.so"
check_compile_pack "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$project/Probe" -p:NetDot2DText=true
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame.ppm" --probe scenes >"$w/ours.log"
test "$(grep -c '^G48 ' "$w/godot.log")" = 5
diff -u <(grep '^G48 ' "$w/godot.log") <(grep '^G48 ' "$w/ours.log")
grep -Fxq 'G48 focus C A' "$w/ours.log"
grep -Fxq 'G48 shortcut False True' "$w/ours.log"
echo "PASS 4.8 .NET resave, SpinBox, reverse layout, directional focus and shortcut binding"
