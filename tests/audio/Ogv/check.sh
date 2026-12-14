#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "OGV experiment evidence: $w"
mkdir -p "$w"/{pack,probe}
${CC:-cc} -std=c11 -O2 -I "$root/src/native" "$here/Color.c" -o "$w/ogv-color"
"$w/ogv-color"
ffmpeg -y -v error -f lavfi -i 'testsrc2=s=96x64:r=10:d=2' \
    -f lavfi -i 'sine=f=997:r=44100:d=2' -c:v libtheora -c:a libvorbis -ac 2 "$w/av.ogv"
ffmpeg -v error -i "$w/av.ogv" -vn -c:a copy "$w/audio.ogg"
ffmpeg -v error -i "$w/av.ogv" -an -c:v copy "$w/silent.ogv"
ffmpeg -v error -i "$w/silent.ogv" -pix_fmt rgba -f rawvideo "$w/reference.rgba"
# Non-aligned dimensions exercise both vector tails and portable chroma paths.
for fmt in yuv420p yuv422p yuv444p; do
    ffmpeg -v error -f lavfi -i 'testsrc2=size=94x62:rate=10:duration=0.4' \
        -an -c:v libtheora -pix_fmt "$fmt" "$w/$fmt.ogv"
    ffmpeg -v error -i "$w/$fmt.ogv" -pix_fmt rgba -f rawvideo "$w/$fmt.rgba"
done

# Make enough video packets to force shared-demux backpressure. The Python
# probe reorders whole pages while keeping each logical stream intact.
ffmpeg -v error -f lavfi -i 'testsrc2=s=960x540:r=30:d=4' \
    -f lavfi -i 'sine=f=997:r=44100:d=1' -c:v libtheora -q:v 10 -c:a libvorbis "$w/skew-source.ogv"

if [[ $# == 3 ]]; then
    stb=$(realpath "$1"); vorbis=$(realpath "$2"); ogv=$(realpath "$3")
elif [[ $# == 0 ]]; then
    stb="$w/stb"; vorbis="$w/vorbis"; ogv="$w/ogv"
    for flavor in stb vorbis ogv; do
        flags=()
        case $flavor in vorbis) flags=(xiph_vorbis);; ogv) flags=(ogv);; esac
        NETDOT2D_TEST_BRIDGE_DIR= NETDOT2D_NATIVE_DEPS=static NETDOT2D_XIPH_VORBIS=OFF NETDOT2D_OGV=OFF \
            check_build_bridge "$w/$flavor" --profile full "${flags[@]}"
    done
else
    echo "Usage: $0 [STB_BRIDGE_DIR XIPH_BRIDGE_DIR OGV_BRIDGE_DIR]" >&2; exit 2
fi
for variant in "$stb" "$vorbis" "$ogv"; do
    readelf -d "$variant/libnetdot2d.so" > "$w/needed.txt"
    ! grep -Eq 'NEEDED.*(libogg|libvorbis|libtheora)' "$w/needed.txt" || exit 1
    stat -Lc '%n %s bytes' "$variant/libnetdot2d.so"
done
python3 "$here/native.py" "$w" "$stb" "$vorbis" "$ogv"
cp "$here/Probe.cs.in" "$w/probe/OgvProbe.cs"
cat >"$w/scene.json" <<'JSON'
{"Version":10,"Width":96,"Height":64,"Nodes":[{"Parent":-1,"Name":"Probe","Kind":"Node2D","Script":"OgvProbe","X":0,"Y":0,"Width":0,"Height":0,"Layer":0,"Centered":false,"Fields":{}}]}
JSON
cat >"$w/pack/Bindings.g.cs" <<'CS'
using Godot;
using NetDot2D.Pack;
namespace NetDot2D.Runtime;
internal static class Bindings
{
    public static Node Create(NodeRecord r, Assets a) => new OgvProbe();
}
CS
check_pack_encode "$w/scene.json" "$w/pack/scene.ndb"
check_compile_pack "$w/pack"
check_jit "$w" -p:NetDot2DProbeSources="$w/probe" -p:NetDot2DIncludeSamples=false -p:NetDot2DAudio=true
check_runtime_path "$ogv"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
dll="$(check_jit_dll "$w")"
dotnet "$dll" capture "$w/pack" "$w/first.ppm" --size 96x64 -- first "$w/silent.ogv"
dotnet "$dll" capture "$w/pack" "$w/later.ppm" --size 96x64 -- later "$w/silent.ogv"
dotnet "$dll" capture "$w/pack" "$w/with-audio.ppm" --audio "$w/mix.f32" -- mix "$w/av.ogv"
timeout 12 dotnet "$dll" "$w/pack" -- live "$w/av.ogv" | tee "$w/live.log"
grep -q 'PASS OGV reached EOF' "$w/live.log"
# A packaged video must play even when no loose media or shaders are present.
mkdir -p "$w/pack/media" "$w/only"
cp "$w/av.ogv" "$w/pack/media/movie.ogv"
printf '\001\002\003\004' >"$w/pack/media/marker.bin"
dotnet run --project "$root/tools/NetDot2D.Cli" -- dev pack bundle "$w/pack" "$w/only/game.ndpack"
dotnet "$dll" capture "$w/only/game.ndpack" "$w/archive.ppm" --audio "$w/archive.f32" -- archive res://media/movie.ogv
cmp "$w/with-audio.ppm" "$w/archive.ppm"
cmp "$w/mix.f32" "$w/archive.f32"
test "$(find "$w/only" -type f | wc -l)" -eq 1
echo "PASS single-file pack: OGV video and mixer output identical, no extracted resources"
python3 - "$w" <<'PY'
from array import array
from pathlib import Path
import sys

w = Path(sys.argv[1])
first = (w/'first.ppm').read_bytes()
later = (w/'later.ppm').read_bytes()
assert first != later and len(set(first[-96*64*3:])) > 16 and len(set(later[-96*64*3:])) > 16
samples = array('f', (w/'mix.f32').read_bytes())
assert len(samples) == 30720 and max(samples) > .05 and min(samples) < -.05
print('PASS Vulkan video frame changes and shared audio mixer PCM output')
PY
