#!/usr/bin/env bash
# One build workspace. The visual portion requires DISPLAY; core trace is headless.
set -euo pipefail
here="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL 3.4.16 source tree}"
: "${SDL_BUILD_AUDIO:?Directory containing libSDL3.so and libSDL3.so.0}"
w="$(mktemp -d)"
echo "Foundation evidence: $w"
check_stage "$w"
project="$w/GodotDemo"
check_prepare_author "$project" "$w/import.log"
check_export "$project" 25 \
 res://scenes/FoundationMain.tscn "$w/pack" res://scenes/FoundationVisual.tscn
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w"
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
export SDL_VIDEODRIVER=offscreen
dotnet "$dll" capture "$w/pack" "$w/jit.ppm" --probe scenes >"$w/jit.log"
timeout 25 "$GODOT" --headless --fixed-fps 60 --path "$project" res://scenes/FoundationMain.tscn >"$w/official.log" 2>&1
diff -u <(grep '^BASE ' "$w/official.log") <(grep '^BASE ' "$w/jit.log")
test "$(grep -c '^BASE ' "$w/jit.log")" = 13
echo "PASS 13 traces: atlas animation with variable frame times, loop and backward one-shot, physics timer, idle tween and transform track"
if [[ -n "${DISPLAY:-}" ]]; then
  check_pack_inspect "$w/pack/scene.ndb" "$w/scene-view.json"
  python3 - "$w" <<'PY'
import json,sys
from pathlib import Path
w=Path(sys.argv[1])
p=w/'scene-view.json'
pack=json.loads(p.read_text())
pack['Nodes']=pack['Scenes']['res://scenes/FoundationVisual.tscn']
p.write_text(json.dumps(pack))
PY
  check_pack_encode "$w/scene-view.json" "$w/pack/scene.ndb"
  dotnet "$dll" capture "$w/pack" "$w/visual.ppm" --size 320x200 >"$w/visual.log"
  timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy res://scenes/CameraVerify.tscn \
      -- "$w/official.png" res://scenes/FoundationVisual.tscn >"$w/visual-official.log" 2>&1
  python3 - "$w" <<'PY'
from PIL import Image,ImageChops
from pathlib import Path
import sys
w=Path(sys.argv[1])
a,b=[Image.open(w/s).convert('RGB') for s in ('official.png','visual.ppm')]
assert a.getbbox() and not ImageChops.difference(a,b).getbbox()
print('PASS cropped, flipped and transformed sprite matches all 64,000 reference RGB pixels')
PY
fi
