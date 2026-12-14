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
cat >"$game/Switch.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Switch.cs" id="1"]
[node name="Switch" type="Node2D"]
script = ExtResource("1")
SCENE
cat >"$game/Switch.cs" <<'CS'
using Godot;
public partial class Switch : Node2D {}
CS

props=(-m:1 -p:UseSharedCompilation=false)
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR")
fi
dotnet build "$game/Game.csproj" "${props[@]}"
publish() {
    local output="$1"
    shift
    (cd "$game" && dotnet msbuild Game.csproj -nologo -v:minimal -t:Publish -p:_IsPublishing=true -p:Configuration=Debug \
        "-p:PublishDir=$output/" "${props[@]}" "$@") >"$w/publish.log" 2>&1
}
reject() {
    if publish "$w/rejected" -p:NoBuild=true "$@"; then
        cat "$w/publish.log"
        echo "Published despite mismatched compiled game: $*" >&2
        return 1
    fi
    grep -F 'Remove --no-build' "$w/publish.log"
    test ! -e "$w/rejected/Game.dll"
}

publish "$w/external" -p:NoBuild=true || { cat "$w/publish.log"; exit 1; }
test -s "$w/external/pack.ndpack"
reject -p:NetDot2DEmbedPack=true
reject -p:NetDot2DEntryScene=res://Switch.tscn
reject -p:NetDot2DPublishBackend=metal
sed -i 's/Color(1, 0, 0, 1)/Color(0, 1, 0, 1)/' "$game/Main.tscn"
publish "$w/replaced-external" -p:NoBuild=true || { cat "$w/publish.log"; exit 1; }
if cmp -s "$w/external/pack.ndpack" "$w/replaced-external/pack.ndpack"; then
    echo 'External assets did not refresh' >&2
    exit 1
fi

publish "$w/embedded-built" -p:NetDot2DEmbedPack=true || { cat "$w/publish.log"; exit 1; }
publish "$w/embedded-nobuild" -p:NoBuild=true -p:NetDot2DEmbedPack=true || { cat "$w/publish.log"; exit 1; }
test ! -e "$w/embedded-nobuild/pack.ndpack"
dotnet "$w/embedded-nobuild/Game.dll" capture - "$w/embedded.ppm"
reject -p:NetDot2DEmbedPack=false
sed -i 's/Color(0, 1, 0, 1)/Color(0, 0, 1, 1)/' "$game/Main.tscn"
reject -p:NetDot2DEmbedPack=true

publish "$w/external-rebuilt" -p:NetDot2DEmbedPack=false || { cat "$w/publish.log"; exit 1; }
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
echo 'PASS no-build publish validates layout, backend, bindings and embedded content; external assets can refresh'
