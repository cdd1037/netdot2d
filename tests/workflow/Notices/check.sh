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
