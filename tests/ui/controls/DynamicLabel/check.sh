#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
p="$w/project"
mkdir -p "$p"
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=184
window/size/viewport_height=108
[rendering]
environment/defaults/default_clear_color=Color(0, 0, 0, 1)
GODOT
check_scene "$p/Entry.tscn" res://DynamicLabelProbe.cs Entry Control
cp "$here/Probe.cs.in" "$p/DynamicLabelProbe.cs"
cat >"$p/Game.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
PROJECT
check_build_bridge "$w/bridge" text
check_runtime_path "$w/bridge"
export SDL_VIDEODRIVER=offscreen
props=(-p:UseSharedCompilation=false "-p:NetDot2DNativeDir=$w/bridge")
dotnet build "$p/Game.csproj" -m:1 "${props[@]}"
archive="$p/bin/Debug/net10.0/pack.ndpack"
# A scene without a text node must not silently borrow a font from the pack.
if grep -aqF 'fonts/' "$archive"; then
    echo "Script-only fixture unexpectedly contains a packed font" >&2
    exit 1
fi
dotnet run --project "$p/Game.csproj" --no-build -- capture "$archive" "$w/frame.ppm" >"$w/run.log"
grep -Fxq 'DYNAMIC_LABEL measured and inherited' "$w/run.log"
cp "$root/samples/assets/NetDot2D-CJK-Test.ttf" "$p/Custom.ttf"
cat >>"$p/project.godot" <<'GODOT'
[gui]
theme/custom_font="res://Custom.ttf"
GODOT
dotnet build "$p/Game.csproj" -m:1 "${props[@]}" -p:NetDot2DEmbedPack=true
dotnet run --project "$p/Game.csproj" --no-build -- capture - "$w/custom.ppm" -- custom >"$w/custom.log"
grep -Fxq 'DYNAMIC_LABEL measured and inherited' "$w/custom.log"
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w/frame.ppm" "$w/custom.ppm" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
for name in sys.argv[1:]:
    p = ppm_pixels(Path(name), 184, 108)
    assert any(min(p(x,y)) >= 150 for y in range(8, 38) for x in range(8, 148)), f"{name}: script-only text was not painted"
    assert any(g >= 150 and r == b == 0 for y in range(55, 91) for x in range(16, 152)
        for r,g,b in [p(x,y)]), f"{name}: inherited font and tint were not painted after reparent"
PY
echo 'PASS script-only Label with built-in or custom project font, minimum size, and theme inheritance'
