#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
echo "Startup UI evidence: $w"
p="$w/project"
mkdir -p "$p/Probe"
cp "$here/Probe.cs.in" "$p/Probe/StartupUiProbe.cs"
cp "$here/ButtonsProbe.cs.in" "$p/Probe/StartupButtonsProbe.cs"
cp "$here/StartupUi.tscn" "$p/Dynamic.tscn"
cp "$here/Buttons.tscn" "$p/DynamicButtons.tscn"
sed -e '/^\[ext_resource /d' -e '/^script = /d' -e 's/^layer = 1$/layer = 3/' \
    -e '$a text = "Audit"' "$p/Dynamic.tscn" >"$p/Static.tscn"
sed -e '/^\[ext_resource /d' -e '/^script = /d' \
    -e '/^offset_bottom = 49\.0$/a text = "Button Audit"' \
    -e '/^offset_bottom = 110\.0$/a text = "Check Audit"' \
    "$p/DynamicButtons.tscn" >"$p/StaticButtons.tscn"
cat >"$p/project.godot" <<'PROJECT'
config_version=5
[display]
window/size/viewport_width=160
window/size/viewport_height=180
[rendering]
environment/defaults/default_clear_color=Color(0, 0, 0, 1)
PROJECT

check_build_bridge "$w" text
check_runtime_path "$w"
for mode in Dynamic Static DynamicButtons StaticButtons; do
    out="$w/$mode"
    dotnet run --project "$root/tools/NetDot2D.Cli" -- export "$p" "res://$mode.tscn" -o "$out/pack"
    check_compile_pack "$out/pack"
    check_jit "$out" -p:NetDot2DProbeSources="$p/Probe" -p:NetDot2DText=true
    SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$out")" capture "$out/pack" "$out/frame.ppm" >"$out/run.log"
done
core="$w/CoreButtons"
mkdir -p "$core"
ln -s "$w/DynamicButtons/pack" "$core/pack"
check_jit "$core" -p:NetDot2DProbeSources="$p/Probe" -p:NetDot2DText=false
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$core")" capture "$core/pack" "$core/frame.ppm" >"$core/run.log"
if grep -q '^STARTUP UI hit ' "$w/Dynamic/run.log"; then
    echo 'Plain capture injected mouse input.' >&2
    exit 1
fi
NETDOT2D_TEST_CAPTURE=clicks SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w/Dynamic")" \
    capture "$w/Dynamic/pack" "$w/clicks.ppm" >"$w/clicks.log"
grep -Fxq 'STARTUP UI hit red' "$w/clicks.log"
if grep -Fxq 'STARTUP UI hit blue' "$w/clicks.log"; then
    echo 'The lower CanvasLayer received a click.' >&2
    exit 1
fi
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
from pathlib import Path
import sys
from pixels import ppm_pixels
w = Path(sys.argv[1])
dynamic_file, static_file = (w / mode / 'frame.ppm' for mode in ('Dynamic', 'Static'))
dynamic, static = (ppm_pixels(f, 160, 180) for f in (dynamic_file, static_file))
assert static(40, 140) == (255, 0, 0), 'static red layer control'
assert any(static(x, y) != (0, 0, 0) for y in range(50, 95) for x in range(155)), 'static default font control'
color = dynamic(40, 140)
caption = sum(dynamic(x, y) != (0, 0, 0) for y in range(50, 95) for x in range(155))
assert color == (255, 0, 0) and caption > 0, (f'_Ready layer pixel {color}', f'_Ready caption pixels {caption}')
assert dynamic_file.read_bytes() == static_file.read_bytes(), 'runtime changes must match static scene pixels'

# A separate scene contains no Label, theme or project font to bootstrap text.
dynamic_buttons, static_buttons = (w / mode / 'frame.ppm' for mode in ('DynamicButtons', 'StaticButtons'))
reference = ppm_pixels(static_buttons, 160, 180)
core = ppm_pixels(w / 'CoreButtons' / 'frame.ppm', 160, 180)
for name, top, bottom in (('Button', 12, 43), ('CheckBox', 72, 103)):
    assert any(min(reference(x, y)) >= 200 for y in range(top, bottom) for x in range(45, 145)), name
    assert not any(min(core(x, y)) >= 200 for y in range(top, bottom) for x in range(45, 145)), name
assert dynamic_buttons.read_bytes() == static_buttons.read_bytes(), 'button captions set in _Ready must render'
PY
echo 'PASS startup CanvasLayer order and GUI picking, and default fonts for initially empty Label, Button and CheckBox'
