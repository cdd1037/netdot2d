#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
echo "Source theme evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
mkdir "$project/Probe"
cp "$here/Probe.cs.in" "$project/Probe/SourceThemeProbe.cs"
cp "$here/"*.tres "$here/Theme.tscn" "$project/"
sed -i '/^\[gui\]$/a theme/custom="res://ProjectTheme.tres"' "$project/project.godot"
check_build_bridge "$w" text
cli=(dotnet run --project "$root/tools/NetDot2D.Cli" --)
export_source() {
    env -u GODOT -u NETDOT2D_GODOT_SRC "${cli[@]}" export "$project" res://Theme.tscn -o "$1" --bridge "$w/libnetdot2d.so" "${@:2}"
}
export_source "$w/pack"
test ! -e "$project/.godot"
check_compile_pack "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$project/Probe" -p:NetDot2DText=true
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame.ppm" >"$w/run.log"
diff -u "$here/expected.txt" <(grep '^THEME ' "$w/run.log")
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w/frame.ppm" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
p = ppm_pixels(Path(sys.argv[1]), 320, 200)
assert p(20, 22) == (0, 0, 255), p(20, 22)
assert p(120, 8) in ((127,0,127),(128,0,128)), "authored scroller paints its panel"
assert p(302,55)==(0,255,0) and p(313,55)!=(0,255,0), "authored ItemList scroll track is inset"
assert any(p(x,y)[1]>170 and p(x,y)[2]>170 and p(x,y)[0]<55
    for x in range(159,221) for y in range(118,149)), "selected rich text uses its authored tint"
assert p(22, 22) in ((0,127,0),(0,128,0)), p(22, 22)
assert p(40, 45) in ((127,31,63),(128,32,64)), p(40, 45)
assert p(160, 30)[0]>240 and p(160, 30)[1]<40, p(160, 30)
assert any(p(x,y)[1]>128 for x in range(20,140) for y in range(80,110)), "override font tint"
assert any(p(x,y)[0]>128 for x in range(156,299) for y in range(80,110)), "project font tint"
assert p(38,166)==(255,0,255), "slider track without a custom grabber"
assert any(p(x,y)[1]>128 and p(x,y)[2]>128 and p(x,y)[0]<80
    for x in range(172,205) for y in range(155,177)), "label uses theme shadow offset"
assert any(p(x,y)[0]>140 and p(x,y)[2]>140 and p(x,y)[1]<80
    for x in range(239,302) for y in range(155,178)), "dynamic percentage uses tint"
PY
if [[ -n "${GODOT:-}" ]]; then
    dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
    check_import "$project" "$w/import.log"
    timeout 25 "$GODOT" --headless --path "$project" res://Theme.tscn --quit-after 2 >"$w/official.log" 2>&1
    diff -u "$here/expected.txt" <(grep '^THEME ' "$w/official.log")
fi
# The project font has no editor-generated metric table. It must still load and draw.
sed -i '/^default_font =/d' "$project/ProjectTheme.tres"
sed -i '/^\[gui\]$/a theme/custom_font="res://ProjectFont.tres"' "$project/project.godot"
export_source "$w/project-font" --include-notices
cp -r "$w/pack/programs" "$w/project-font/"
test ! -e "$w/pack/THIRD-PARTY-NOTICES.txt"
test -s "$w/project-font/THIRD-PARTY-NOTICES.txt"
! grep -Fq "===== Open Sans =====" "$w/project-font/THIRD-PARTY-NOTICES.txt"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/project-font" "$w/font.ppm" >"$w/font.log"
grep -Fxq 'THEME caption 24/8/1/res://ProjectFont.tres' "$w/font.log"
cmp "$w/frame.ppm" "$w/font.ppm"

sed -i 's@^AccentFrame/base_type = .*@AccentFrame/base_type = \&"TightFrame"@' "$project/LocalTheme.tres"
if export_source "$w/invalid" >"$w/invalid.log" 2>&1; then
    echo "Cyclic Theme should fail" >&2; exit 1
fi
grep -Eq 'res://LocalTheme.tres:[0-9]+: cyclic Theme variation' "$w/invalid.log"
test ! -e "$w/invalid"
echo "PASS source Theme inheritance, control overrides, font and style rendering"
