#!/usr/bin/env bash
# Compare TextureProgressBar to the pinned official editor instead of a geometric guess.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w="$(mktemp -d)"
echo "Radial progress evidence: $w"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
p="$w/GodotDemo/RadialProgress"; mkdir -p "$p"
cp "$here/Checks/RadialProgress/RadialProgressProbe.cs.in" "$p/RadialProgressProbe.cs"
cat >"$w/GodotDemo/RadialProgressProbe.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://RadialProgress/RadialProgressProbe.cs" id="1"]
[node name="RadialProgress" type="Control"]
script=ExtResource("1")
SCENE
dotnet build "$w/GodotDemo/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$w/GodotDemo" --editor --import >"$w/import.log" 2>&1
timeout 30 "$GODOT" --headless --path "$w/GodotDemo" res://Export.tscn -- res://RadialProgressProbe.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
"${CC:-cc}" -shared -fPIC -O2 -Wall -Wextra -Werror -I"$SDL_SRC/include" -L"$SDL_BUILD_AUDIO" \
    "$here/Native/gpu.c" -lSDL3 -o "$w/libslim2d_gpu.so"
dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" -m:1 -p:UseSharedCompilation=false \
    -p:Slim2DPack="$w/pack" -p:Slim2DProbeSources="$p"
dll="$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll"
export LD_LIBRARY_PATH="$w:$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
timeout 25 "$GODOT" --path "$w/GodotDemo" --display-driver x11 --audio-driver Dummy res://CameraVerify.tscn \
    -- "$w/official.png" res://RadialProgressProbe.tscn >"$w/official.log" 2>&1
SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$dll" "$w/pack" "$w/jit.ppm" --size=320x200 >"$w/jit.log" 2>&1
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
