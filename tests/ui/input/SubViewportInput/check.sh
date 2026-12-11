#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET}" "${DISPLAY:?Isolated test X11 display}"
w=$(mktemp -d)
echo "SubViewport input evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/SubViewportInput"
cp "$here/Probe.cs.in" "$p/SubViewportInput/SubInputProbe.cs"
cp "$here/Scene.tscn" "$p/SubViewportInput.tscn"
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://SubViewportInput.tscn "$w/pack"
check_pack_inspect "$w/pack/scene.ndb" "$w/scene-view.json"
python3 -c 'import json,sys; assert any(n.get("OffscreenViewport",{}).get("DisableInput") for n in json.load(open(sys.argv[1]))["Nodes"] if n.get("OffscreenViewport"))' "$w/scene-view.json"
check_compile_pack "$w/pack"
check_build_bridge "$w" text
check_jit "$w" -p:NetDot2DProbeSources="$p/SubViewportInput" -p:NetDot2DNodeProfile=scene -p:NetDot2DText=true
check_runtime_path "$w"
SDL_VIDEODRIVER=x11 python3 "$here/x11.py" "$w/player.log" dotnet "$(check_jit_dll "$w")" "$w/pack"
