#!/usr/bin/env bash
# Headless reference plus one JIT build; no X11 display or publishing is required.
set -euo pipefail
here="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 stable .NET executable}"
w="$(mktemp -d)"
echo "Timer evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
check_prepare_author "$project" "$w/import.log"
check_export "$project" 25 res://scenes/TimerMain.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w"
check_offscreen_capture "$w" "$w/timer.ppm" --probe scenes >"$w/jit.log"
timeout 25 "$GODOT" --headless --fixed-fps 60 --path "$project" res://scenes/TimerMain.tscn >"$w/official.log" 2>&1
diff -u <(grep '^TIMER ' "$w/official.log") <(grep '^TIMER ' "$w/jit.log")
test "$(grep -c '^TIMER ' "$w/jit.log")" = 8
grep -q '^TIMER done stopped=True$' "$w/jit.log"
echo "PASS all 8 Timer traces at 60 Hz: ready, pause/resume, idle shot/restart, fixed repeat and stop"
