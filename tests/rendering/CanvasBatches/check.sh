#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot .NET}"
w=$(mktemp -d)
echo "Canvas batch evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/CanvasBatches"
cp "$here/Probe.cs.in" "$p/CanvasBatches/CanvasBatchProbe.cs"
check_scene "$p/CanvasBatches.tscn" res://CanvasBatches/CanvasBatchProbe.cs CanvasBatches Node2D
check_prepare_author "$p" "$w/import.log"
check_export "$p" 30 res://CanvasBatches.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p/CanvasBatches"
check_runtime_path "$w"
export SDL_VIDEODRIVER=offscreen
NETDOT2D_FORCE_UNBATCHED_QUADS=1 NETDOT2D_FORCE_UNCULLED_SPRITES=1 dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/baseline.ppm"
dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/optimized.ppm"
cmp "$w/baseline.ppm" "$w/optimized.ppm"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w/optimized.ppm" <<'PYCODE'
import sys
from pathlib import Path
from pixels import ppm_pixels

pixel=ppm_pixels(Path(sys.argv[1]),320,200)
assert pixel(44,177)==(255,0,0), "queued old image vanished after replacement"
assert pixel(64,177)==(0,0,255), "first upload was not preserved"
assert pixel(84,177)==(0,255,0), "second upload was not sampled"
assert pixel(14,189)==(255,255,255), "offscreen node's visible Draw callback was skipped"
PYCODE
echo "PASS consecutive alpha ordering, clips, atlas variants, uniform bank rollover and retained draw callbacks"
