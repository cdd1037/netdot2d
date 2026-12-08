#!/usr/bin/env bash
# One JIT profile and two cold processes per runtime; no release builds.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
source "$here/Checks/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Expedition evidence: $w"
check_stage "$w"
check_prepare_author "$w/GodotDemo" "$w/import.log"
check_export "$w/GodotDemo" 25 res://Expedition/Title.tscn "$w/pack" res://Expedition/World.tscn
check_compile_pack "$w/pack"
check_build_gpu "$w/libnetdot2d_gpu.so"
check_build_text "$w/libnetdot2d_text.so"
check_jit "$w" -p:NetDot2DText=true
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
python3 "$here/Checks/expedition_x11.py" "NetDot2D dual-target demo" "$w/data-official" "$w/godot.log" \
    "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://Expedition/Title.tscn > "$w/godot.trace"
SDL_VIDEODRIVER=x11 python3 "$here/Checks/expedition_x11.py" "NetDot2D SDL3 GPU" "$w/data-slim" "$w/jit.log" \
    dotnet "$dll" "$w/pack" > "$w/jit.trace"
diff -u "$w/godot.trace" "$w/jit.trace"
echo "PASS $(grep -c '^TRAIL ' "$w/jit.trace") identical state lines, save path and bytes, four real X11 processes"
