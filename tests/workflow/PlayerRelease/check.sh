#!/usr/bin/env bash
set -euo pipefail
export CMAKE=/invalid/netdot2d-test-cmake
root=$(cd "$(dirname "$0")/../../.." && pwd)
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir "$w/project" "$w/data"
cp "$root/samples/assets/base.png" "$w/project/icon.png"
printf 'config_version=5\n' > "$w/project/project.godot"
printf '[gd_scene format=3]\n\n[node name="Label" type="Label"]\ntext = "Player smoke"\n' > "$w/project/Main.tscn"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
out="$w/Test Game %"
dotnet "$cli" build --player --rid linux-x64 --project "$w/project" --scene res://Main.tscn -o "$out"
test -f "$out/libcoreclr.so"
test -s "$out/libnetdot2d.so"
test ! -e "$out/libSDL3.so"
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

cd "$root"
dotnet "$cli" build --rid win-x64 --project "$w/project" --scene res://Main.tscn -o "$w/win-dev" -- --texture res://icon.png
textures=("$w/win-dev"/pack/textures/*)
test -s "${textures[0]}"
dotnet "$cli" build --player --rid win-x64 --project "$w/project" --scene res://Main.tscn -o "$w/win-player" --include-notices
test -s "$w/win-player/pack/scene.ndb"
test -s "$w/win-player/coreclr.dll"
test -s "$w/win-player/netdot2d.dll"
test ! -e "$w/win-player/libnetdot2d.so"
test ! -e "$w/win-player/.export-bridge"
test ! -e "$w/win-player/.native-restore"
test ! -e "$w/win-dev/coreclr.dll"
grep -qF SDL "$w/win-player/THIRD-PARTY-NOTICES.txt"
grep -qF Microsoft.NETCore.App "$w/win-player/THIRD-PARTY-NOTICES.txt"
python3 - "$w/win-dev/netdot2d.exe" "$w/win-player/netdot2d.exe" <<'PYTEST'
import struct
import sys

for path, subsystem in zip(sys.argv[1:], [3, 2]):
    with open(path, 'rb') as exe:
        data = exe.read()
    assert data[:2] == b'MZ'
    pe = struct.unpack_from('<I', data, 60)[0]
    assert data[pe:pe+4] == b'PE\0\0'
    assert struct.unpack_from('<H', data, pe + 24 + 68)[0] == subsystem
PYTEST

if [[ -n "${1:-}" ]]; then
    dotnet "$cli" build --player --rid osx-arm64 --moltenvk "$1" --project "$w/project" --scene res://Main.tscn -o "$w/Mac"
    mac="$w/Mac/Mac.app/Contents"
    test -s "$mac/MacOS/libnetdot2d.dylib"
    test -s "$mac/MacOS/libcoreclr.dylib"
    test -s "$mac/MacOS/pack/scene.ndb"
    test -x "$mac/MacOS/netdot2d"
    test -s "$mac/Info.plist"
    cmp "$mac/Frameworks/libMoltenVK.dylib" "$1"
fi
echo 'PASS prebuilt JIT builds, player launch and cross-published desktop layout'
