#!/usr/bin/env bash
# Compare TextureProgressBar to the pinned official editor instead of a geometric guess.
set -euo pipefail
case_dir="$(cd "$(dirname "$0")" && pwd)"
here="$(cd "$case_dir/../../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Radial progress evidence: $w"
check_stage "$w"
p="$w/GodotDemo/RadialProgress"; mkdir -p "$p"
cp "$case_dir/RadialProgressProbe.cs.in" "$p/RadialProgressProbe.cs"
check_scene "$w/GodotDemo/RadialProgressProbe.tscn" "res://RadialProgress/RadialProgressProbe.cs" "RadialProgress" "Control"
check_prepare_author "$w/GodotDemo" "$w/import.log"
check_export "$w/GodotDemo" 30 res://RadialProgressProbe.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
check_jit "$w" -p:NetDot2DProbeSources="$p"
dll="$(check_jit_dll "$w")"
check_runtime_path "$w"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://scenes/CameraVerify.tscn \
    -- "$w/official.png" res://RadialProgressProbe.tscn >"$w/official.log" 2>&1
SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$dll" capture "$w/pack" "$w/jit.ppm" --size 320x200 >"$w/jit.log" 2>&1
python3 - "$w" <<'PY_CHECK'
from pathlib import Path
from PIL import Image
import sys
root=Path(sys.argv[1])
reference,actual=[Image.open(root/name).convert("RGB") for name in ("official.png","jit.ppm")]
assert reference.size==actual.size==(320,200)
for n in range(9):
    x,y=7+n%3*105,7+n//3*63
    def pixels(im):
        crop=im.crop((x,y,x+88,y+55))
        return list(crop.get_flattened_data() if hasattr(crop,"get_flattened_data") else crop.getdata())
    a,b=[pixels(im) for im in (reference,actual)]
    ref_fill={i for i,rgb in enumerate(a) if rgb[2]==238}
    our_fill={i for i,rgb in enumerate(b) if rgb[2]==238}
    mismatch=len(ref_fill^our_fill)
    # Permit GPU edge ownership differences, not a shifted angle, flipped
    # direction, wrong atlas region or stretched source art.
    shared=ref_fill&our_fill
    print(f"case={n} filled={len(ref_fill)}/{len(our_fill)} edge_difference={mismatch}")
    assert mismatch<=10,(n,mismatch)
    assert sum(a[i]!=b[i] for i in shared)<=10,n
    assert bool(ref_fill)==(n!=7),n
print("PASS radial fills: direction, center offset, angular range, atlas UVs, full and zero")
PY_CHECK
