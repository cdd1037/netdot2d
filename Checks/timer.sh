#!/usr/bin/env bash
# Headless reference plus one JIT build; no X11 or publishing is required.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
source "$here/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
w="$(mktemp -d)"
echo "Timer evidence: $w"
check_stage "$w"
dotnet build "$w/GodotDemo/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
check_export "$w/GodotDemo" 25 res://TimerMain.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_gpu "$w/libnetdot2d_gpu.so"
check_jit "$w"
SDL_VIDEODRIVER=offscreen LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
    dotnet "$w/build/bin/NetDot2D.Runtime/release/NetDot2D.Runtime.dll" "$w/pack" "$w/timer.ppm" --scenes >"$w/jit.log"
timeout 25 "$GODOT" --headless --fixed-fps 60 --path "$w/GodotDemo" res://TimerMain.tscn >"$w/official.log" 2>&1
diff -u <(grep '^TIMER ' "$w/official.log") <(grep '^TIMER ' "$w/jit.log")
test "$(grep -c '^TIMER ' "$w/jit.log")" = 8
grep -q '^TIMER done stopped=True$' "$w/jit.log"
echo "PASS all 8 Timer traces at 60 Hz: ready, pause/resume, idle shot/restart, fixed repeat and stop"
