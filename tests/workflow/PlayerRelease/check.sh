#!/usr/bin/env bash
set -euo pipefail
usage() {
    cat <<'HELP'
Usage: check probe PlayerRelease [--windows] [--macos LIBMOLTENVK]
Default (Linux x64): package and launch the local Linux player only.
  --windows             Also check the Windows x64 single-file package layout.
  --macos LIBMOLTENVK    Also check the macOS arm64 single-file package layout.
Cross-platform checks inspect files, not execution on the target OS.
HELP
}

if [[ $# == 1 && ( "$1" == -h || "$1" == --help ) ]]; then
    usage
    exit 0
fi

windows=false
moltenvk=
while (( $# )); do
    case "$1" in
        --windows)
            if "$windows"; then echo 'Duplicate option: --windows' >&2; exit 2; fi
            windows=true
            shift
            ;;
        --macos)
            if [[ -n "$moltenvk" || $# -lt 2 || ! -f "$2" ]]; then
                echo '--macos requires one existing libMoltenVK.dylib path.' >&2
                exit 2
            fi
            moltenvk=$(realpath -- "$2")
            shift 2
            ;;
        *)
            echo "Unknown option: $1" >&2
            usage >&2
            exit 2
            ;;
    esac
done

if [[ "$(uname -s):$(uname -m)" != Linux:x86_64 ]]; then
    echo 'PlayerRelease requires a Linux x64 host.' >&2
    exit 2
fi

export CMAKE=/invalid/netdot2d-test-cmake
root=$(cd "$(dirname "$0")/../../.." && pwd)
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir "$w/project"
printf 'config_version=5\n[application]\nrun/main_scene="res://Main.tscn"\n' > "$w/project/project.godot"
printf '[gd_scene format=3]\n\n[node name="Label" type="Label"]\ntext = "Player smoke"\n' > "$w/project/Main.tscn"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet "$cli" init "$w/project"
out="$w/Test Game %"
dotnet publish "$w/project/netdot2d" -o "$out"
test -f "$out/libcoreclr.so"
test -s "$out/libnetdot2d.so"
test ! -e "$out/libSDL3.so"
test -s "$out/pack.ndpack"
test ! -e "$out/pack"
test ! -e "$out/THIRD-PARTY-NOTICES.txt"
env -i PATH=/usr/bin:/bin "$out/Game" --help | grep -Fq pack.ndpack

# Moving the game must not break the apphost or its adjacent resource pack.
mv "$out" "$w/Moved Game %"
out="$w/Moved Game %"
printf 'corrupt pack' > "$out/pack.ndpack"
if (cd "$w" && env -i PATH=/usr/bin:/bin "$out/Game") >"$w/error" 2>&1; then exit 1; fi
grep -Fq 'unsupported NetDot2D resource archive' "$w/error"

echo 'PASS local Linux player packaging and launch'
if ! "$windows" && [[ -z "$moltenvk" ]]; then
    echo 'SKIP cross-platform packaging (opt in with --windows or --macos)'
    exit 0
fi

if "$windows"; then
    cp "$root/samples/assets/base.png" "$w/project/icon.png"
    printf '\n[netdot2d]\ninclude=PackedStringArray("res://icon.png")\n' >> "$w/project/project.godot"
    dotnet build "$w/project/netdot2d" -r win-x64 -o "$w/win-dev"
    dotnet "$cli" dev pack inspect "$w/win-dev/pack.ndpack" "$w/win-dev.json"
    grep -Fq '"res://icon.png"' "$w/win-dev.json"
    dotnet publish "$w/project/netdot2d" -r win-x64 -o "$w/win-player" -p:NetDot2DIncludeNotices=true -p:OutputType=WinExe -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
    test -s "$w/win-player/pack.ndpack"
    test ! -e "$w/win-player/Game.dll"
    test ! -e "$w/win-player/netdot2d.dll"
    test ! -e "$w/win-player/libnetdot2d.so"
    test ! -e "$w/win-dev/coreclr.dll"
    grep -qF SDL "$w/win-player/THIRD-PARTY-NOTICES.txt"
    python3 - "$w/win-dev/Game.exe" "$w/win-player/Game.exe" <<'PYTEST'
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
    echo 'PASS Windows x64 package layout'
fi

if [[ -n "$moltenvk" ]]; then
    dotnet publish "$w/project/netdot2d" -r osx-arm64 -o "$w/Mac" -p:NetDot2DPublishBackend=vulkan "-p:NetDot2DMoltenVk=$moltenvk" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
    test ! -e "$w/Mac/libnetdot2d.dylib"
    test ! -e "$w/Mac/Game.dll"
    test -s "$w/Mac/pack.ndpack"
    test -x "$w/Mac/Game"
    cmp "$w/Mac/libMoltenVK.dylib" "$moltenvk"
    echo 'PASS macOS arm64 package layout'
fi
