#!/usr/bin/env bash
set -euo pipefail
verify_aot=false
verify_large=false
for arg in "$@"; do
    case "$arg" in
        --verify-aot) verify_aot=true ;;
        --verify-large) verify_large=true ;;
        *) echo 'Usage: check probe EmbeddedPack [--verify-aot] [--verify-large]' >&2; exit 2 ;;
    esac
done
if "$verify_aot" && "$verify_large"; then
    echo 'Run the native AOT test and the large-resource streaming test separately.' >&2
    exit 2
fi
root="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
p="$w/Game Source"
mkdir -p "$p/Probe"
cp "$root/tests/audio/VideoStream/Probe.cs.in" "$p/Probe/VideoSceneProbe.cs"
cp "$root/samples/assets/NetDot2D-CJK-Test.ttf" "$p/font.ttf"
cat >"$p/project.godot" <<'GODOT'
config_version=5
[application]
config/name="Embedded pack test"
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=128
window/size/viewport_height=104
[gui]
theme/custom_font="res://font.ttf"
GODOT
cat >"$p/Entry.tscn" <<'SCENE'
[gd_scene load_steps=3 format=3]

[ext_resource type="Script" path="res://Probe/VideoSceneProbe.cs" id="1"]
[ext_resource type="VideoStreamTheora" path="res://clip.ogv" id="2"]

[node name="Entry" type="Node2D"]
script = ExtResource("1")

[node name="Movie" type="VideoStreamPlayer" parent="."]
offset_right = 96.0
offset_bottom = 64.0
stream = ExtResource("2")
autoplay = true
speed_scale = 0.5
expand = true
bus = &"Bgm"
buffering_msec = 250

[node name="Text" type="Label" parent="."]
offset_left = 4.0
offset_top = 70.0
offset_right = 120.0
offset_bottom = 100.0
theme_override_font_sizes/font_size = 22
text = "你好，世界"
SCENE
cat >"$p/default_bus_layout.tres" <<'BUSES'
[gd_resource type="AudioBusLayout" format=3]
[resource]
bus/0/name = &"Master"
bus/0/send = &""
bus/1/name = &"Bgm"
bus/1/send = &"Master"
bus/1/volume_db = -3.0
BUSES
ffmpeg -v error -f lavfi -i 'testsrc2=s=96x64:r=12:d=1' \
    -f lavfi -i 'sine=f=997:r=44100:d=1' -c:v libtheora -c:a libvorbis "$p/clip.ogv"
if "$verify_large"; then
    # Keep the same playable prefix, but make a full-video read/copy measurable.
    truncate -s +96M "$p/clip.ogv"
fi
if [[ -n "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    bridge="$(cd "$NETDOT2D_TEST_BRIDGE_DIR" && pwd)"
else
    bridge="$w/bridge"
    check_build_bridge "$bridge" --profile full --embed-sdl ogv
fi
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
native="-p:NetDot2DNativeDir=$bridge"
dotnet "$cli" dev build --project "$p" -o "$w/file" -- "$native"
dotnet "$cli" dev build --project "$p" -o "$w/embedded" -- "$native" -p:NetDot2DEmbedPack=true
test -s "$w/file/pack.ndpack"
test ! -e "$w/embedded/pack.ndpack"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
capture() {
    local label="$1" game="$2" pack="$3"
    local command=("$game" capture "$pack" "$w/$label.ppm" --audio "$w/$label.f32")
    if "$verify_large"; then
        python3 - "$w/$label.rss" "${command[@]}" <<'PYRSS'
from pathlib import Path
import resource, subprocess, sys
subprocess.run(sys.argv[2:], check=True)
Path(sys.argv[1]).write_text(str(resource.getrusage(resource.RUSAGE_CHILDREN).ru_maxrss))
PYRSS
    else
        "${command[@]}"
    fi
}
capture file "$w/file/Game" "$w/file/pack.ndpack"
capture embedded "$w/embedded/Game" -
capture override "$w/embedded/Game" "$w/file/pack.ndpack"
for label in embedded override; do
    cmp "$w/file.ppm" "$w/$label.ppm"
    cmp "$w/file.f32" "$w/$label.f32"
done
# Check that equal outputs actually contain glyphs, video and decoded sound.
python3 - "$w" <<'PY'
from pathlib import Path
from array import array
import sys
w = Path(sys.argv[1])
with (w/'file.ppm').open('rb') as image:
    assert image.readline().strip() == b'P6'
    width, height = map(int, image.readline().split())
    assert image.readline().strip() == b'255'
    pixels = image.read()
assert (width, height) == (128, 104)
assert len(set(pixels[:width * 64 * 3])) > 16, 'video rendered blank'
assert any(pixels[width * 70 * 3:]), 'no font glyphs below the video'
samples = array('f')
samples.frombytes((w/'file.f32').read_bytes())
assert any(abs(x) > 0.001 for x in samples), 'video audio rendered silent'
PY
# The manifest resource is selected without an argument; a sidecar is not required.
timeout 12 "$w/embedded/Game" live resume | grep -Fx 'VIDEO Finished'
if "$verify_large"; then
    file_rss="$(cat "$w/file.rss")"
    embedded_rss="$(cat "$w/embedded.rss")"
    # A read/copy of the 96 MiB padding must not occur during playback.
    test "$embedded_rss" -lt "$((file_rss + 48 * 1024))"
    echo "PASS bounded playback of a 96 MiB OGV resource: file RSS=${file_rss} KiB, embedded RSS=${embedded_rss} KiB"
fi
if "$verify_aot"; then
    dotnet "$cli" dev publish --project "$p" -o "$w/aot" -- "$native" -p:NetDot2DEmbedPack=true -p:PublishAot=true
    test ! -e "$w/aot/pack.ndpack"
    test ! -e "$w/aot/Game.dll"
    capture aot "$w/aot/Game" -
    cmp "$w/file.ppm" "$w/aot.ppm"
    cmp "$w/file.f32" "$w/aot.f32"
    echo 'PASS Native AOT embedded font and video'
fi
echo 'PASS same pack, font, video, audio and pause/resume with file or embedded input'
