#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "Y-sort evidence: $w"
mkdir "$w/project"
cp "$here/"{Scene.tscn,project.godot,reference.gd} "$w/project/"
dotnet build "$root/tools/NetDot2D.Cli" -c Release -m:1 -p:UseSharedCompilation=false
dotnet "$root/tools/NetDot2D.Cli/bin/Release/net10.0/NetDot2D.Cli.dll" export "$w/project" res://Scene.tscn -o "$w/pack"
dotnet "$root/tools/NetDot2D.Cli/bin/Release/net10.0/NetDot2D.Cli.dll" dev shaders "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DIncludeSamples=false
check_offscreen_capture "$w" "$w/frame.ppm" --size 128x112
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w/frame.ppm" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels
at = ppm_pixels(Path(sys.argv[1]), 128, 112)
for point, color in {
    (20, 15): (0, 255, 0),
    (20, 30): (255, 0, 0),
    (45, 30): (255, 255, 0),
    (70, 30): (0, 0, 255),
    (90, 30): (255, 255, 255),
}.items():
    assert at(*point) == color, (point, at(*point), color)
print("PASS exported Y-sort draws expected overlap, equal Y, Z, and nested transformed pixels")
PY
if [[ -n "${GODOT:-}" && -n "${DISPLAY:-}" ]]; then
    timeout 25 "$GODOT" --path "$w/project" --display-driver x11 --rendering-method mobile \
        --rendering-driver vulkan --audio-driver Dummy --resolution 128x112 \
        --script res://reference.gd -- "$w/godot.png"
    PYTHONDONTWRITEBYTECODE=1 python3 - "$w" <<'PY'
from pathlib import Path
import sys
from PIL import Image
root = Path(sys.argv[1])
netdot = Image.open(root / "frame.ppm").convert("RGB")
godot = Image.open(root / "godot.png").convert("RGB")
for point in ((20, 15), (20, 30), (45, 30), (70, 30), (90, 30)):
    assert godot.getpixel(point) == netdot.getpixel(point), point
print("PASS five Y-sort overlap probe pixels match Godot Vulkan")
PY
fi
