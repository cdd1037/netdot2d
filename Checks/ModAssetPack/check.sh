#!/usr/bin/env bash
# Read-only resource sidecar mount (no Godot PCK decoding in the runner).
set -euo pipefail
here="$(cd "$(dirname "$0")/../.." && pwd)"
: "${GODOT:?Official Godot .NET executable}"
w="$(mktemp -d)"
echo "MOD sidecar evidence: $w"
export XDG_CONFIG_HOME="$w/xdg-config";mkdir "$XDG_CONFIG_HOME"
p="$w/GodotDemo"
python3 "$here/Tools/sync.py" "$here/GodotDemo" "$p"
python3 "$here/Tools/sync.py" "$here/Contract" "$w/Contract"
cp "$here/Checks/ModAssetPack/OverlayProbe.cs.in" "$p/OverlayProbe.cs"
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
for name,width in (("first",1),("second",2),("bad",3)):
 (w/(name+".pck")).write_bytes(b"synthetic legacy manifest path; not parsed")
 d=w/(name+".pck.slim2d");(d/"textures").mkdir(parents=True)
 rgba=struct.pack("<II",width,1)+bytes((15,55,115,255))*width
 key=hashlib.sha256(rgba).hexdigest()+".rgba"
 (d/"textures"/key).write_bytes(rgba if name!="bad" else b"invalid blob")
 (d/"scene.json").write_text(json.dumps({"Version":7,"Width":1,"Height":1,"Nodes":[],
     "Textures":{"res://mod/probe.png":key},
     "AnimationLibraries":{"res://mod/unit.tres":{"Clips":[{"Name":"idle","Length":width/2,"Loop":0,"Tracks":[]}]}}}))
PY
dotnet build "$p/Demo.csproj" -m:1 --disable-build-servers >"$w/authoring.log"
timeout 60 "$GODOT" --headless --path "$p" --editor --import >"$w/import.log" 2>&1
timeout 25 "$GODOT" --headless --path "$p" res://Export.tscn -- res://OverlayProbe.tscn "$w/pack"
python3 "$here/Tools/compile.py" "$w/pack"
mkdir "$w/probe";cp "$p/OverlayProbe.cs" "$w/probe/"
dotnet build "$here/Runner" -c Release "--artifacts-path" "$w/build" -m:1 --disable-build-servers \
    -p:Slim2DProbeSources="$w/probe" -p:Slim2DPack="$w/pack" >"$w/build.log"
SDL_VIDEODRIVER=offscreen timeout 25 dotnet "$w/build/bin/Slim2D.Runner/release/Slim2D.Runner.dll" \
    "$w/pack" "$w/overlay.ppm" --scenes -- "$w" | tee "$w/slim2d.log"
grep -q '^PASS converted MOD lookup, non-replacing and replacing order, corrupted blob rejection$' "$w/slim2d.log"
