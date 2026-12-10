#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir "$w/project" "$w/data"
printf 'config_version=5\n' > "$w/project/project.godot"
printf '[gd_scene format=3]\n\n[node name="Label" type="Label"]\ntext = "Player smoke"\n' > "$w/project/Main.tscn"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
out="$w/Test Game %"
dotnet "$cli" build --player --project "$w/project" --scene res://Main.tscn -o "$out"
test -f "$out/libcoreclr.so"
test -x "$out/NetDot2D.desktop"
test -s "$out/pack/scene.ndb"
test ! -e "$out/THIRD-PARTY-NOTICES.txt"
env -i PATH=/usr/bin:/bin "$out/netdot2d" --help | grep -Fq pack.ndpack

# Deliberate error before opening a GPU: default resource selection and player log on the actual apphost.
printf 'corrupt pack' > "$out/pack.ndpack"
cd "$w"
if env -i HOME="$w" XDG_DATA_HOME="$w/data" "$out/netdot2d" 2>"$w/error"; then
    exit 1
fi
grep -Fq 'unsupported NetDot2D resource archive' "$w/error"
grep -Fq 'unsupported NetDot2D resource archive' "$w"/data/NetDot2D/logs/player*.log
# Use a file-backed GLib launch (gio launch loads the keyfile without exposing its path).
mv "$out" "$w/Moved Game %"
if env -i HOME="$w" PATH=/usr/bin:/bin XDG_DATA_HOME="$w/data" python3 - "$w/Moved Game %/NetDot2D.desktop" <<'PYTEST'
import ctypes as c
import os
import sys
import time

try:
    gio = c.CDLL("libgio-2.0.so.0")
except OSError:
    sys.exit(77)
gio.g_desktop_app_info_new_from_filename.argtypes = [c.c_char_p]
gio.g_desktop_app_info_new_from_filename.restype = c.c_void_p
gio.g_app_info_launch.argtypes = [c.c_void_p, c.c_void_p, c.c_void_p, c.c_void_p]
gio.g_app_info_launch.restype = c.c_int
app = gio.g_desktop_app_info_new_from_filename(os.fsencode(sys.argv[1]))
assert app and gio.g_app_info_launch(app, None, None, None)
time.sleep(0.2)
PYTEST
then
    for i in {1..25}; do
        logs=("$w"/data/NetDot2D/logs/player*.log)
        matches=$(grep -lF 'unsupported NetDot2D resource archive' "${logs[@]}" | wc -l)
        if [[ "$matches" -eq 2 ]]; then break; fi
        sleep 0.2
    done
    test "$matches" -eq 2
else
    test "$?" -eq 77
fi
echo 'PASS self-contained Linux player and relocated desktop launcher'
