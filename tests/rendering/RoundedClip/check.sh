#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "Rounded clip evidence: $w"
mkdir "$w/project"
cp "$here/"{Scene.tscn,project.godot,reference.gd} "$w/project/"
dotnet run --project "$root/tools/NetDot2D.Cli" -- export "$w/project" res://Scene.tscn -o "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DIncludeSamples=false
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame" --size 192x112,240x140,384x224,192x112
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels
w = Path(sys.argv[1])
for i, s in enumerate((1, 1.25, 2), 1):
    pixel = ppm_pixels(w / f"frame.{i}.ppm", int(192*s), int(112*s))
    def at(x, y):
        return pixel(int(x*s), int(y*s))
    assert at(16, 30)[0] in (127, 128) and at(16, 30)[1:] == (0, 0)
    # Opaque green over opaque red, then apply the mask to the composite.
    assert at(42, 30)[0] == 0 and at(42, 30)[1] in (127, 128) and at(42, 30)[2] == 0
    for point in [(12, 12), (25, 70), (106, 27), (104, 89), (172, 89)]:
        assert at(*point) == (0, 0, 0), (i, point, at(*point))
    assert at(120, 41) in ((255, 127, 0), (255, 128, 0))
    assert at(144, 42) == (0, 0, 255)
    assert at(115, 89) == (0, 255, 255)
    assert at(175, 17) == (255, 0, 255)
    assert any(0 < at(x, y)[0] < 127 for x in range(12, 26) for y in range(12, 26))
assert (w / "frame.1.ppm").read_bytes() == (w / "frame.4.ppm").read_bytes()
print("PASS composited Alpha, antialiased corners, both mask modes, scissor restore and resize")
PY
if [[ -n "${GODOT:-}" && -n "${DISPLAY:-}" ]]; then
    for size in 192x112 240x140 384x224; do
        timeout 25 "$GODOT" --path "$w/project" --display-driver x11 --rendering-method mobile --rendering-driver vulkan \
            --audio-driver Dummy --resolution "$size" --script res://reference.gd -- "$w/godot-$size.png" >"$w/godot-$size.log" 2>&1
    done
    python3 - "$w" <<'PY'
from pathlib import Path
from PIL import Image, ImageChops
import sys
w = Path(sys.argv[1])
for i, size in enumerate(("192x112", "240x140", "384x224"), 1):
    reference = Image.open(w / f"godot-{size}.png").convert("RGB")
    actual = Image.open(w / f"frame.{i}.ppm").convert("RGB")
    assert reference.size == actual.size
    delta = ImageChops.difference(actual, reference)
    assert all(high <= 1 for _, high in delta.getextrema()), (size, delta.getbbox())
print("PASS Godot Vulkan: every RGB channel within one level at 1×, 1.25× and 2×")
PY
fi
