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
run/main_scene="uid://main"
GODOT
cat >"$game/Main.tscn" <<'SCENE'
[gd_scene load_steps=2 format=3 uid="uid://main"]
[ext_resource type="Script" path="res://Main.cs" id="1"]
[node name="Main" type="Node2D"]
script = ExtResource("1")
SCENE
cat >"$game/Main.cs" <<'CS'
using Godot;
public partial class Main : Node2D
{
    public override void _Ready()
    {
        GD.Print("BEFORE_EDIT");
        GetTree()!.Quit();
    }
}
CS
props=(-p:UseSharedCompilation=false)
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    props+=("-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR")
fi
# Restore the game and its source exporter together. Later builds must not start another restore.
dotnet restore "$game/Game.csproj" -m:1 "${props[@]}"
build() {
    dotnet build "$game/Game.csproj" --no-restore -m:1 "${props[@]}" "$@" >"$w/build.log" 2>&1 ||
        { cat "$w/build.log"; return 1; }
    if grep -Fq 'Determining projects to restore' "$w/build.log"; then
        cat "$w/build.log"
        return 1
    fi
}
hit() { grep -q 'NetDot2D pack up to date' "$w/build.log"; ! grep -q 'SOURCE PACK' "$w/build.log"; }
miss() { grep -q 'SOURCE PACK' "$w/build.log"; ! grep -q 'NetDot2D pack up to date' "$w/build.log"; }
pack="$game/obj/Debug/net10.0/netdot2d/payload/pack.ndpack"

build
miss
stamp="$(stat -c '%i %y' "$pack")"
# Even with a publish backend configured, ordinary build must use the Vulkan pack
# and must not probe either target-specific tool.
NETDOT2D_SPIRV_CROSS="$w/not-installed" NETDOT2D_DXC="$w/not-installed" build -p:NetDot2DPublishBackend=d3d12
hit
NETDOT2D_SPIRV_CROSS="$w/not-installed" NETDOT2D_DXC="$w/not-installed" build -p:NetDot2DPublishBackend=metal
hit
sed -i 's/BEFORE_EDIT/AFTER_EDIT/' "$game/Main.cs"
timeout 45 dotnet run --no-restore --verbosity normal --project "$game/Game.csproj" "${props[@]}" >"$w/build.log" 2>&1 || { cat "$w/build.log"; exit 1; }
hit
grep -Fxq 'AFTER_EDIT' "$w/build.log"
dotnet publish "$game/Game.csproj" --no-restore -c Debug -m:1 "${props[@]}" -o "$w/publish" >"$w/build.log" 2>&1 || { cat "$w/build.log"; exit 1; }
hit
cmp "$pack" "$w/publish/pack.ndpack"
test ! -e "$game/bin/Debug/net10.0/NetDot2D.Cli.dll"
test ! -e "$w/publish/NetDot2D.Cli.dll"
! grep -Fq 'NetDot2D.Cli' "$w/publish/Game.deps.json"
test "$(stat -c '%i %y' "$pack")" = "$stamp"

# A binding-signature change cannot reuse an archive written for another script ID.
sed -i '/using Godot;/a namespace Game;' "$game/Main.cs"
build
miss
test "$(stat -c '%i %y' "$pack")" != "$stamp"

# Adding a UID candidate, including a duplicate, must invalidate the scene search.
cp "$game/Main.tscn" "$game/Duplicate.tscn"
if dotnet build "$game/Game.csproj" --no-restore -m:1 "${props[@]}" >"$w/build.log" 2>&1; then
    echo 'Unexpectedly built despite duplicate scene UID' >&2
    exit 1
fi
grep -q 'uid://main matches' "$w/build.log"
rm "$game/Duplicate.tscn"
build
hit

printf '{"textures":["res://art.png"]}\n' >"$game/netdot2d.json"
printf '%s' 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==' | base64 -d >"$game/art.png"
build
miss
palette="$(sha256sum "$pack")"
printf '%s' 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYPj/HwADAgH/5ncLrgAAAABJRU5ErkJggg==' | base64 -d >"$game/art.png"
build
miss
test "$(sha256sum "$pack")" != "$palette"
printf '[params]\nprocess/fix_alpha_border=false\n' >"$game/art.png.import"
build
miss
rm "$game/art.png.import"
build
miss

mv "$game/art.png" "$w/art.png"
if dotnet build "$game/Game.csproj" --no-restore -m:1 "${props[@]}" >"$w/build.log" 2>&1; then
    echo 'Unexpectedly reused the pack after a required asset was removed' >&2
    exit 1
fi
rm "$game/netdot2d.json"
build
miss

rm "$pack"
build
miss
dotnet clean "$game/Game.csproj" -m:1 "${props[@]}" >/dev/null
test ! -e "$pack"
test ! -e "$game/obj/Debug/net10.0/netdot2d.compiled"
build -p:NetDot2DEmbedPack=true
miss
test ! -e "$game/bin/Debug/net10.0/pack.ndpack"
stamp="$(stat -c '%i %y' "$pack")"
build
hit
test -s "$game/bin/Debug/net10.0/pack.ndpack"
build -p:NetDot2DEmbedPack=true
hit
test ! -e "$game/bin/Debug/net10.0/pack.ndpack"
test "$(stat -c '%i %y' "$pack")" = "$stamp"
# A sync tool can overwrite a file in place while preserving its mtime.
cat >>"$game/Main.tscn" <<'SCENE'
[node name="Palette" type="ColorRect" parent="."]
offset_right = 16.0
offset_bottom = 16.0
color = Color(1, 0, 0, 1)
SCENE
build
miss
palette="$(sha256sum "$pack")"
python3 - "$game/Main.tscn" <<'PYFILE'
import os, sys
from pathlib import Path
file = Path(sys.argv[1])
stamp = file.stat()
old = file.read_bytes()
new = old.replace(b"Color(1, 0, 0, 1)", b"Color(0, 1, 0, 1)")
assert len(new) == len(old) and new != old
file.write_bytes(new)
os.utime(file, ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
assert file.stat().st_mtime_ns == stamp.st_mtime_ns
PYFILE
build
miss
test "$(sha256sum "$pack")" != "$palette"
build
hit

# A corrupted prepared archive with preserved metadata must be regenerated too.
palette="$(sha256sum "$pack")"
python3 - "$pack" <<'PYFILE'
import os, sys
with open(sys.argv[1], "r+b") as f:
    stamp = os.fstat(f.fileno())
    f.write(b"\0")
os.utime(sys.argv[1], ns=(stamp.st_atime_ns, stamp.st_mtime_ns))
PYFILE
test "$(sha256sum "$pack")" != "$palette"
build
miss
test "$(sha256sum "$pack")" = "$palette"

echo 'PASS game build/run/publish reuse the pack for body edits; binding, UID, texture, import, deletion, clean and same-stamp edits invalidate'
