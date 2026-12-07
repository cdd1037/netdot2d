#!/usr/bin/env bash
# Headless reference plus one JIT build; no X11 or publishing is required.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
w="$(mktemp -d)"
echo "Timer evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 25 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://TimerMain.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
 "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false -p:Slim2DPack="$w/pack"
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
    dotnet "$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll" "$w/pack" "$w/timer.ppm" --scenes >"$w/jit.log"
timeout 25 "$GODOT" --headless --fixed-fps 60 --path "$w/GodotDemo" res://TimerMain.tscn >"$w/official.log" 2>&1
diff -u <(grep '^TIMER ' "$w/official.log") <(grep '^TIMER ' "$w/jit.log")
test "$(grep -c '^TIMER ' "$w/jit.log")" = 8
grep -q '^TIMER done stopped=True$' "$w/jit.log"
echo "PASS all 8 Timer traces at 60 Hz: ready, pause/resume, idle shot/restart, fixed repeat and stop"
