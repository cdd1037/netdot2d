#!/usr/bin/env bash
# Read-only resource sidecar mount (no Godot PCK decoding in the runner).
set -euo pipefail
here="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$here/tests/lib/runtime.sh"
: "${GODOT:?Official Godot .NET executable}"
w="$(mktemp -d)"
echo "MOD sidecar evidence: $w"
export XDG_CONFIG_HOME="$w/xdg-config";mkdir "$XDG_CONFIG_HOME"
p="$w/GodotDemo"
check_stage "$w" "$p"
cp "$here/tests/resources/ModAssetPack/OverlayProbe.cs.in" "$p/OverlayProbe.cs"
cat >"$p/OverlayProbe.tscn" <<'TSCN'
[gd_scene format=3]
[ext_resource type="Script" path="res://OverlayProbe.cs" id="1"]
[node name="OverlayProbe" type="Node"]
script = ExtResource("1")
TSCN
python3 - "$w" <<'PY'
from pathlib import Path
import hashlib, json, struct, sys
w=Path(sys.argv[1])
for name,width in (("first",1),("second",2),("bad",3),("bad-shape",4)):
 (w/(name+".pck")).write_bytes(b"synthetic legacy manifest path; not parsed")
 d=w/(name+".pck.netdot2d");(d/"textures").mkdir(parents=True)
 rgba=struct.pack("<II",width,2)
 rgba+=bytes((15,55,115,255))*width + bytes((185,70,35,163))*width
 if name=="bad-shape": rgba=rgba[:-4]
 key=hashlib.sha256(rgba).hexdigest()+".rgba"
 (d/"textures"/key).write_bytes(rgba if name!="bad" else rgba[:-1]+b"\0")
 (w/(name+"-fixture.json")).write_text(json.dumps({"Version":10,"Width":1,"Height":1,"Nodes":[],
     "Textures":{"res://mod/probe.png":key},
     "AnimationLibraries":{"res://mod/unit.tres":{"Clips":[{"Name":"idle","Length":width/2,"Loop":0,"Tracks":[]}]}}}))
PY
for name in first second bad bad-shape; do
    check_pack_encode "$w/$name-fixture.json" "$w/$name.pck.netdot2d/scene.ndb"
done
check_prepare_author "$p" "$w/import.log"
check_export "$p" 25 res://OverlayProbe.tscn "$w/pack"
check_compile_pack "$w/pack"
check_build_bridge "$w"
mkdir "$w/probe";cp "$p/OverlayProbe.cs" "$w/probe/"
check_jit "$w" -p:NetDot2DProbeSources="$w/probe"
check_runtime_path "$w"
SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$(check_jit_dll "$w")" \
    capture "$w/pack" "$w/overlay.ppm" --probe scenes -- "$w" | tee "$w/netdot2d.log"
grep -q '^PASS converted MOD lookup, non-replacing and replacing order, corrupted blob rejection$' "$w/netdot2d.log"
