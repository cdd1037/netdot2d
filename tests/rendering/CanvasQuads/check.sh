#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot .NET}"
w=$(mktemp -d)
echo "Canvas quad evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/CanvasQuads"
cp "$here/Probe.cs.in" "$p/CanvasQuads/CanvasQuadProbe.cs"
check_scene "$p/CanvasQuads.tscn" res://CanvasQuads/CanvasQuadProbe.cs CanvasQuads Node2D
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://CanvasQuads.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p/CanvasQuads"
check_runtime_path "$w"
export SDL_VIDEODRIVER=offscreen
NETDOT2D_FORCE_SPLIT_TEXTURE_TILES=1 NETDOT2D_FORCE_SPLIT_NINE_PATCH=1 dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/split.ppm"
dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/optimized.ppm"
cmp "$w/split.ppm" "$w/optimized.ppm"
echo "PASS nine-patches, hidden centers, nearest/linear filtering and all tiled flip combinations"
