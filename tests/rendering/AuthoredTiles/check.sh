#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
source "$here/../../lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
cp "$here/Probe.cs" "$w/"
cat >"$w/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=88
window/size/viewport_height=36
GODOT
python3 - "$w" <<'PY'
import base64, struct, sys, zlib
from pathlib import Path
w=Path(sys.argv[1])
palettes=((0xff0000,0x00ff00,0x0000ff,0xffff00),(0x00ffff,0xff00ff,0xffffff,0xff8000))
width,height=11,20
pixels=bytearray(width*height*3)
def tile(u,v,colors):
    for y in range(4):
        for x in range(4):
            i=((v+y)*width+u+x)*3
            pixels[i:i+3]=colors[(y//2)*2+x//2].to_bytes(3,'big')
tile(1,2,palettes[0])
tile(1,16,palettes[1])
tile(7,2,(0xffffff,)*4)
def chunk(kind,data):
    return struct.pack('>I',len(data))+kind+data+struct.pack('>I',zlib.crc32(kind+data))
raw=b''.join(b'\0'+pixels[y*width*3:(y+1)*width*3] for y in range(height))
(w/'atlas.png').write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',width,height,8,2,0,0,0))+
                            chunk(b'IDAT',zlib.compress(raw))+chunk(b'IEND',b''))
cells=[(-17,0,3,0,0,0),(-16,0,3,0,0,4096),(0,0,3,0,0,16384),(1,0,3,0,0,2|16384|4096)]
encoded=base64.b64encode(b'\0\0'+b''.join(struct.pack('<hhHHHH',*c) for c in cells)).decode()
(w/'Tiles.tres').write_text("""[gd_resource type="TileSet" format=3]
[ext_resource type="Texture2D" path="res://atlas.png" id="AtlasTexture"]
[sub_resource type="TileSetAtlasSource" id="Atlas"]
texture = ExtResource("AtlasTexture")
margins = Vector2i(1, 2)
separation = Vector2i(2, 3)
texture_region_size = Vector2i(4, 4)
0:0/animation_columns = 1
0:0/animation_separation = Vector2i(0, 1)
0:0/animation_speed = 2.0
0:0/animation_frame_0/duration = 0.2
0:0/animation_frame_1/duration = 0.4
0:0/0 = 0
0:0/2 = 2
0:0/2/flip_v = true
0:0/2/transpose = true
1:0/0 = 0
[resource]
tile_size = Vector2i(4, 4)
sources/3 = SubResource("Atlas")
""")
away=base64.b64encode(b'\0\0'+struct.pack('<hhHHHH',0,0,3,0,0,0)).decode()
(w/'Main.tscn').write_text(f"""[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="Probe"]
[ext_resource type="TileSet" path="res://Tiles.tres" id="Tiles"]
[node name="Root" type="Node2D"]
script = ExtResource("Probe")
[node name="Layer" type="TileMapLayer" parent="."]
position = Vector2(72, 8)
tile_set = ExtResource("Tiles")
tile_map_data = PackedByteArray("{encoded}")
[node name="ScriptLayer" type="TileMapLayer" parent="."]
position = Vector2(72, 24)
tile_set = ExtResource("Tiles")
[node name="Away" type="TileMapLayer" parent="."]
position = Vector2(2048, 24)
tile_set = ExtResource("Tiles")
tile_map_data = PackedByteArray("{away}")
""")
PY
check_build_bridge "$w/native" --embed-sdl --profile full
cat >"$w/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><NetDot2DNativeDir>$w/native</NetDot2DNativeDir></PropertyGroup>
  <Import Project="$check_root/src/NetDot2D.Game.props" />
</Project>
XML
dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false
check_runtime_path "$w/native"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
out="$w/bin/Debug/net10.0"
for frame in 1 10 20; do
    dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/$frame.ppm" --probe scenes -- "$frame"
done
PYTHONDONTWRITEBYTECODE=1 PYTHONPATH="$check_root/tests/lib" python3 - "$w" <<'PY'
import sys
from pathlib import Path
from pixels import ppm_pixels
w=Path(sys.argv[1])
palettes=((0xff0000,0x00ff00,0x0000ff,0xffff00),(0x00ffff,0xff00ff,0xffffff,0xff8000))
# 0.1s first frame, 0.2s second frame, then loop.
for frame,colors in [(1,palettes[0]),(10,palettes[1]),(20,palettes[0])]:
    p=ppm_pixels(w/f'{frame}.ppm',88,36)
    for u,v,flip_x,flip_y,transpose in [
        (4,8,False,False,False),(8,8,True,False,False),(72,8,False,False,True),
        (76,8,False,False,False),(8,24,False,False,False),(72,24,False,False,True),
    ]:
        for x in range(4):
            for y in range(4):
                sx,sy=3-x if flip_x else x,3-y if flip_y else y
                if transpose:sx,sy=sy,sx
                expected=tuple(colors[(sy//2)*2+sx//2].to_bytes(3,'big'))
                assert p(u+x,v+y)==expected, (frame,u,v,x,y,p(u+x,v+y),expected)
    assert p(4,24)==(0,0,0), ("erased cell",frame,p(4,24))
    if frame == 1:
        assert p(44,24)==(0,0,0) and p(49,24)==(0,0,0),("offscreen",frame)
    else:
        expected=tuple(colors[0].to_bytes(3,'big'))
        assert p(44,24)==expected,("current animation on first visible frame or re-entry",frame,p(44,24),expected)
        assert p(49,24)==((255,255,255) if frame==10 else (0,0,0)),("offscreen edit and erase across re-entry",frame,p(49,24))
print("PASS external TileSet, atlas margins, animated signed chunks, offscreen edits and re-entry pixels")
PY
