#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET}"
"$GODOT" --version | grep -Eq '^4\.8\.stable\.mono\.'
w="$(mktemp -d)"
echo "Auto font evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
mkdir "$project/Probe"
cp "$here/Probe.cs.in" "$project/Probe/AutoFontProbe.cs"
cp "$here/AutoFont.tscn" "$project/"
dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
check_import "$project" "$w/import.log"
timeout 25 "$GODOT" --headless --path "$project" res://AutoFont.tscn --quit-after 10 >"$w/godot.log" 2>&1
check_build_bridge "$w"
dotnet run --project "$root/tools/NetDot2D.Cli" -- export "$project" res://AutoFont.tscn -o "$w/pack" --bridge "$w/libnetdot2d.so"
check_compile_pack "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$project/Probe" -p:NetDot2DText=true
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame.ppm" --probe scenes >"$w/ours.log"
test "$(grep -c '^FIT ' "$w/godot.log")" = 4
diff -u <(grep '^FIT ' "$w/godot.log") <(grep '^FIT ' "$w/ours.log")
python3 - "$w/frame.ppm" <<'PYTEST'
import sys
with open(sys.argv[1], "rb") as f:
    assert f.readline().strip() == b"P6"
    width, height = map(int, f.readline().split())
    assert f.readline().strip() == b"255"
    pixels = f.read()
def bounds(x0, y0, x1, y1, match):
    points = []
    for y in range(y0,y1):
        for x in range(x0,x1):
            at = 3*(y*width+x)
            if match(*pixels[at:at+3]):
                points.append((x,y))
    assert points, "missing fitted glyphs"
    return min(x for x,y in points), max(y for x,y in points)-min(y for x,y in points)+1
white = lambda r,g,b: min(r,g,b)>64
red = lambda r,g,b: r>64 and g==b==0
plain_x, plain_h = bounds(4,4,124,48,white)
red_x, red_h = bounds(130,4,310,58,red)
white_x, white_h = bounds(130,4,310,58,white)
assert plain_x >= 12 and 5 <= plain_h <= 14, (plain_x, plain_h)
assert 138 <= red_x < white_x and 1.6 <= red_h/white_h <= 2.5, (red_x, red_h, white_x, white_h)
PYTEST
echo "PASS Godot 4.8 Label and RichTextLabel font fitting, resize, theme and BBCode"
