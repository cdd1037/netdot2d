#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "SubViewport evidence: $w"
check_stage "$w"
p="$w/GodotDemo"
mkdir "$p/SubViewportProbe"
cp "$here/Probe.cs.in" "$p/SubViewportProbe/ViewportProbe.cs"
cp "$here/World.cs.in" "$p/SubViewportProbe/ViewportWorld.cs"
cp "$here/Scene.tscn" "$p/SubViewportProbe.tscn"
cp "$here/Instance.tscn" "$p/SubviewInstance.tscn"
cp "$here/Texture.tres" "$p/SubviewTexture.tres"
check_build_bridge "$w"
cli="$root/tools/NetDot2D.Cli"
export_scene() {
    dotnet run --no-build --project "$cli" -- export "$p" "res://$1.tscn" -o "$w/$2" --bridge "$w/libnetdot2d.so"
}
dotnet build "$cli" -m:1
export_scene SubViewportProbe pack
reject() {
    if export_scene Invalid rejected >"$w/rejected.log" 2>&1; then
        echo "Invalid viewport scene exported: $1" >&2
        exit 1
    fi
    grep -F "$1" "$w/rejected.log"
}
sed 's@NodePath("Hud/Preview/View")@NodePath("Missing")@' "$here/Scene.tscn" >"$p/Invalid.tscn"
reject 'node path not found: Missing'
sed 's@NodePath("Hud/Preview/View")@NodePath("Hud")@' "$here/Scene.tscn" >"$p/Invalid.tscn"
reject 'ViewportTexture target is not a SubViewport'
sed 's@name="Mirror" type="TextureRect" parent="Hud"@name="Mirror" type="TextureRect" parent="Hud/Preview/View"@' "$here/Scene.tscn" >"$p/Invalid.tscn"
reject 'including self-references and cycles'
cp "$here/Scene.tscn" "$p/Invalid.tscn"
printf '\n[node name="Nested" type="SubViewport" parent="Frozen"]\n' >>"$p/Invalid.tscn"
reject 'nested SubViewport rendering is not supported'
rm "$p/Invalid.tscn"
dotnet "$cli/bin/Debug/net10.0/NetDot2D.Cli.dll" dev shaders "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$p/SubViewportProbe"
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen dotnet "$(check_jit_dll "$w")" capture "$w/pack" "$w/frame" --size 320x200,448x264,480x264
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$root/tests/lib" python3 - "$w" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
root=Path(sys.argv[1])
for i,(w,h) in enumerate(((320,200),(448,264),(480,264)),1):
    p=ppm_pixels(root/f"frame.{i}.ppm",w,h)
    assert p(25,25) in ((0,127,128),(0,128,127),(0,128,128)),p(25,25)
    assert p(244,24)==p(25,25),(p(244,24),p(25,25))
    assert p(90,40)==(0,0,255),p(90,40)
    assert p(39,67)==(255,255,255),p(39,67)
    assert p(260,110)==(255,0,0),p(260,110)  # Once must not redraw after resizing main viewport.
    assert p(95,158)==(255,0,0),p(95,158)    # Each instance reads its own viewport.
    assert p(130,158)==(0,255,0),p(130,158)
    assert p(294,165)==(255,0,255),p(294,165)  # AnimatedSprite2D samples an already rendered WhenVisible viewport.
    assert p(38,35)==p(25,25)
    assert p(w//2-10,68)==(255,255,0)
    expected=((255,0,0),(0,0,255),(0,255,0))[i-1]
    assert p(270,185)==expected,(i,p(270,185),expected)
    mirror_expected=(255,0,0) if i<3 else (0,255,0)
    assert p(254,185)==mirror_expected,(i,p(254,185),mirror_expected)
    parent_expected=(255,0,0) if i==1 else (0,255,0)
    assert p(309,185)==parent_expected,(i,p(309,185),parent_expected)
    during_draw=(0,0,0) if i==1 else (0,255,255)
    assert p(36,196)==during_draw,(i,p(36,196),during_draw)  # Resize invalidates first frame, then Once freezes the retry.
    rearmed=(255,0,0) if i==1 else (0,255,0)
    assert p(65,185)==rearmed,(i,p(65,185),rearmed)
    if i>1:
        assert p(150,68)==(0,0,255),p(150,68)  # Right anchor follows the resized offscreen buffer.
print("PASS SubViewportContainer and authored ViewportTexture pixels, local instances, independent camera, resize, alpha and UPDATE_ONCE")
PY
