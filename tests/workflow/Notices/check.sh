#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir "$w/project"
printf 'config_version=5\n' > "$w/project/project.godot"
cat > "$w/project/Main.tscn" <<'SCENE'
[gd_scene format=3]

[node name="Label" type="Label"]
text = "Notice test"
SCENE
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet "$cli" export "$w/project" res://Main.tscn -o "$w/default"
test ! -e "$w/default/THIRD-PARTY-NOTICES.txt"
test ! -e "$w/default/fonts/OpenSans-OFL.txt"
dotnet "$cli" export "$w/project" res://Main.tscn -o "$w/opt-in" --include-notices
grep -Fxq '===== Open Sans =====' "$w/opt-in/THIRD-PARTY-NOTICES.txt"
grep -Fq 'SIL OPEN FONT LICENSE' "$w/opt-in/THIRD-PARTY-NOTICES.txt"
dotnet "$cli" dev pack bundle "$w/opt-in" "$w/game.ndpack"
if grep -Faq 'THIRD-PARTY-NOTICES.txt' "$w/game.ndpack"; then
    echo 'Notices should be shipped alongside the archive, not in it' >&2
    exit 1
fi
echo 'PASS export notices are opt-in and stay outside the archive'

# A deployment-only edit must leave the compiled resource archive untouched.
# This fixture never loads its bridge: the Label has no source texture or audio.
mkdir -p "$w/bridge/licenses"
touch "$w/bridge/libnetdot2d.so"
printf 'original bridge license\n' >"$w/bridge/licenses/SDL3.txt"
cat >> "$w/project/project.godot" <<'GODOT'
[application]
run/main_scene="res://Main.tscn"
GODOT
cat > "$w/project/Game.csproj" <<MSBUILD
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
MSBUILD
props=(-p:UseSharedCompilation=false "-p:NetDot2DCli=$cli" "-p:NetDot2DNativeDir=$w/bridge")
dotnet restore "$w/project/Game.csproj" -m:1 "${props[@]}"
build() {
    dotnet build "$w/project/Game.csproj" --no-restore -m:1 "${props[@]}" "$@" >"$w/build.log" 2>&1 ||
        { cat "$w/build.log"; return 1; }
}
assets="$w/project/obj/Debug/net10.0/netdot2d/payload/pack.ndpack"
bin="$w/project/bin/Debug/net10.0"
notice="$bin/THIRD-PARTY-NOTICES.txt"

build
test ! -e "$notice"
stamp="$(stat -c '%i %y' "$assets")"
build -p:NetDot2DIncludeNotices=true
grep -Fq 'pack up to date' "$w/build.log"
test "$(stat -c '%i %y' "$assets")" = "$stamp"
grep -Fxq 'original bridge license' "$notice"
grep -Fxq '===== Open Sans =====' "$notice"

printf 'revised bridge license\n' >"$w/bridge/licenses/SDL3.txt"
printf 'SDL fixture\n' >"$w/bridge/libSDL3.so.0"
build -p:NetDot2DIncludeNotices=true
grep -Fq 'pack up to date' "$w/build.log"
test "$(stat -c '%i %y' "$assets")" = "$stamp"
grep -Fxq 'revised bridge license' "$notice"
cmp "$w/bridge/libSDL3.so.0" "$bin/libSDL3.so.0"

build
grep -Fq 'pack up to date' "$w/build.log"
test ! -e "$notice"
test "$(stat -c '%i %y' "$assets")" = "$stamp"
echo 'PASS game notices and deployment libraries update without rebuilding the pack'
