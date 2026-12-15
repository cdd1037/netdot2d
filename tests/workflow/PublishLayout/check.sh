#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/../../.." && pwd)"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
game="$w/Game With Spaces"
mkdir -p "$game"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy

cat >"$game/Game.csproj" <<MSBUILD
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
MSBUILD
cat >"$game/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=64
window/size/viewport_height=64
GODOT
cat >"$game/Main.tscn" <<'SCENE'
[gd_scene format=3]
[node name="Main" type="ColorRect"]
offset_right = 64.0
offset_bottom = 64.0
color = Color(1, 0, 0, 1)
SCENE
props=(-m:1 -p:UseSharedCompilation=false)
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR")
fi
dotnet publish "$game" "${props[@]}" -o "$w/external"
test -s "$w/external/pack.ndpack"
sed -i 's/Color(1, 0, 0, 1)/Color(0, 1, 0, 1)/' "$game/Main.tscn"
dotnet publish "$game" "${props[@]}" --no-restore -p:NetDot2DEmbedPack=true -o "$w/embedded"
test ! -e "$w/embedded/pack.ndpack"
dotnet "$w/embedded/Game.dll" capture - "$w/embedded.ppm"
sed -i 's/Color(0, 1, 0, 1)/Color(0, 0, 1, 1)/' "$game/Main.tscn"
dotnet publish "$game" "${props[@]}" --no-restore -o "$w/external-rebuilt"
test -s "$w/external-rebuilt/pack.ndpack"
if dotnet "$w/external-rebuilt/Game.dll" capture - "$w/stale.ppm"; then
    echo 'Full build retained an old embedded pack' >&2
    exit 1
fi
dotnet "$w/external-rebuilt/Game.dll" capture "$w/external-rebuilt/pack.ndpack" "$w/external.ppm"
python3 - "$w/embedded.ppm" "$w/external.ppm" <<'PYFILE'
import sys
from pathlib import Path
for name, expected in zip(sys.argv[1:], (bytes((0, 255, 0)), bytes((0, 0, 255)))):
    rgb = Path(name).read_bytes().split(b"\n", 3)[-1]
    assert rgb[(32 * 64 + 32) * 3: (32 * 64 + 32) * 3 + 3] == expected, name
PYFILE
echo 'PASS incremental publish switches between external and embedded packs and refreshes assets'
