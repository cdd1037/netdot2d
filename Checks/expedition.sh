#!/usr/bin/env bash
# One JIT profile and two cold processes per runtime; no release builds.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Expedition evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://Expedition/Title.tscn "$w/pack" res://Expedition/World.tscn
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
read -ra cf <<< "${SLIM_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
read -ra ll <<< "${SLIM_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror "${cf[@]}" "$here/Native/text.c" "${ll[@]}" -o "$w/libslim2d_text.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack" -p:Slim2DText=true
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
python3 "$here/Checks/expedition_x11.py" "Slim2D dual-target demo" "$w/data-official" "$w/godot.log" \
    "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://Expedition/Title.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/Checks/expedition_x11.py" "Slim2D SDL3 GPU" "$w/data-slim" "$w/jit.log" \
    dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
echo "PASS $(grep -c '^TRAIL ' "$w/jit.trace") identical state lines, save path and bytes, four real X11 processes"
