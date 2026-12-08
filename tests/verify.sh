#!/usr/bin/env bash
# Build the complete profile and compare its Label and PCM tests against the reference.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET}"
if [[ "${1:-dev}" == dev ]]; then
    "$here/build.sh" full "" jit
    d="$here/.netdot2d-cache/full/run"
    SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy LD_LIBRARY_PATH="$d${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
      "$d/netdot2d" "$d/pack" "$d/dev.ppm" --text >/dev/null
    echo "Development smoke passed (JIT, one profile)"
    exit
fi
[[ "$1" == release ]] || { echo "Usage: $0 [dev|release]" >&2; exit 2; }
w="$(mktemp -d)"; echo "Evidence: $w"
work="$w/authoring"
NETDOT2D_BUILD_WORKSPACE="$work" "$here/build.sh" full "$w/release" | tee "$w/build.log"
project="$work/GodotDemo"
export LIBGL_ALWAYS_SOFTWARE=1
timeout 25 "$GODOT" --path "$project" --display-driver x11 --audio-driver Dummy \
 res://scenes/TextVerify.tscn -- "$w/official.png" >"$w/official-text.log" 2>&1
timeout 25 "$GODOT" --headless --path "$project" --audio-driver Dummy res://scenes/AudioVerify.tscn >"$w/official.log" 2>&1
timeout 25 "$GODOT" --headless --path "$project" --audio-driver Dummy res://scenes/UiVerify.tscn >"$w/ui-official.log" 2>&1
dotnet build "$here/src/Runtime" -c Release --artifacts-path "$w/jit" -m:1 -p:UseSharedCompilation=false \
 -p:NetDot2DPack="$work/pack" -p:NetDot2DAudio=true -p:NetDot2DText=true
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy LD_LIBRARY_PATH="$w/release${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
 dotnet "$w/jit/bin/NetDot2D.Runtime/release/NetDot2D.Runtime.dll" "$w/release/pack" "$w/jit.ppm" --text "$w/jit.f32" | tee "$w/jit.log"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy "$w/release/netdot2d" "$w/release/pack" "$w/native.ppm" --text "$w/native.f32" | tee "$w/native.log"
for mode in jit native; do
    diff <(grep '^TEXT ' "$w/official-text.log") <(grep '^TEXT ' "$w/$mode.log")
done
cmp "$w/jit.ppm" "$w/native.ppm"
ln -s "$w/release/pack" "$w/audio-pack"
python3 "$here/tests/lib/verify_audio.py" "$w"
python3 - "$w" <<'PY'
from pathlib import Path
from PIL import Image
import sys
w=Path(sys.argv[1])
# Rasterizer/hinting can differ. Verify that both snapshots contain two rendered lines
# in an area clear of the sprite and the button graphics.
reference=None
for p in ['official.png','jit.ppm','native.ppm']:
    img=Image.open(w/p).convert('RGB')
    assert img.size==(448,264)
    # Text at x < 65 is away from the underlying sprite.
    rows=[y for y in range(16,115) if any(max(img.getpixel((x,y)))>=190 for x in range(16,65))]
    parts=[(a,b) for a,b in zip(rows,rows[1:]) if b-a>=4]
    assert len(rows)>20 and len(parts)==1,p
    if reference is None:reference=rows
    else:assert rows==reference,(p,rows,reference)
print("Label geometry, two rendered lines, and dynamic text matched")
PY
