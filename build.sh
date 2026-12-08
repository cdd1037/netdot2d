#!/usr/bin/env bash
# One publish entry. Profiles select features from this same source tree.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
profile="${1:-full}"
mode="${3:-aot}"
if ! [[ "$profile" =~ ^(full|silent|core)$ && "$mode" =~ ^(jit|aot)$ ]]; then
    echo "Usage: $0 full|silent|core [OUTPUT] [aot|jit]" >&2; exit 2
fi
owned_work= pack=
cleanup() {
    [[ -z "$pack" ]] || rm -rf -- "$pack"
    [[ -z "$owned_work" ]] || rm -rf -- "$owned_work"
}
trap cleanup EXIT
if [[ "$mode" == jit ]]; then
    w="$here/.netdot2d-cache/$profile"
    out="$(realpath -m "${2:-$w/run}")"
elif [[ -n "${NETDOT2D_BUILD_WORKSPACE:-}" ]]; then
    # Release verification needs the authored project and generated bindings.
    w="$(realpath -m "$NETDOT2D_BUILD_WORKSPACE")"
    out="$(realpath -m "${2:-$here/dist/$profile}")"
    if [[ -e "$w" ]] && [[ ! -d "$w" || -n "$(ls -A "$w")" ]]; then
        echo "Build workspace must be empty: $w" >&2; exit 2
    fi
else
    owned_work="$(mktemp -d)"; w="$owned_work"
    out="$(realpath -m "${2:-$here/dist/$profile}")"
fi
mkdir -p "$w"
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 3.4.16 headers}"
: "${LIBPNG_SRC:?Path to extracted libpng source (see README.md)}"
GODOT="$(realpath "$GODOT")"
if [[ "$mode" == aot || "$out" != "$w/run" ]]; then
    if [[ -e "$out" ]] && [[ -n "$(ls -A "$out")" ]]; then echo "Output must be empty: $out" >&2; exit 2; fi
fi
echo "Build workspace: $w"
mkdir -p "$out/pack"
for dir in GodotDemo Contract; do python3 "$here/Tools/sync.py" "$here/$dir" "$w/$dir"; done
project="$w/GodotDemo"
flags=(); audio=0; text=0
case "$profile" in
  full)
    scene=Mainline; : "${SDL_BUILD_AUDIO:?Build SDL with NETDOT2D_AUDIO=ON}"
    sdl="$SDL_BUILD_AUDIO"; flags=(-p:NetDot2DAudio=true -p:NetDot2DText=true); audio=1; text=1 ;;
  silent)
    scene=TextMain; : "${SDL_BUILD_SILENT:?Build SDL with NETDOT2D_AUDIO=OFF}"
    sdl="$SDL_BUILD_SILENT"; flags=(-p:NetDot2DText=true); text=1 ;;
  core)
    scene=ShaderMain; : "${SDL_BUILD_SILENT:?Build SDL with NETDOT2D_AUDIO=OFF}"
    sdl="$SDL_BUILD_SILENT" ;;
esac
dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$project" --editor --import >"$w/import.log" 2>&1
pack="$(mktemp -d "$w/scan.XXXXXX")"
"$GODOT" --headless --path "$project" res://Export.tscn -- "res://$scene.tscn" "$pack"
python3 "$here/Tools/compile.py" "$pack"
python3 "$here/Tools/sync.py" "$pack" "$w/pack"
"$here/Tools/build-native-gpu.sh" "$out/libnetdot2d_gpu.so" "$sdl"
if ((audio)); then
    "$here/Tools/build-native-audio.sh" "$out/libnetdot2d_audio.so" "$sdl"
    if [[ "${NETDOT2D_MP3:-OFF}" == ON ]]; then
        cp "$here/Native/vendor/dr_mp3-LICENSE.txt" "$out/"
    else
        rm -f -- "$out/dr_mp3-LICENSE.txt"
    fi
fi
if ((text)); then
    read -ra cf <<< "${NETDOT2D_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
    read -ra ll <<< "${NETDOT2D_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
    "${CC:-cc}" -shared -fPIC -O2 "${cf[@]}" "$here/Native/text.c" "${ll[@]}" -o "$out/libnetdot2d_text.so"
fi
cp -L "$sdl/libSDL3.so.0" "$out/"; strip --strip-unneeded "$out/"*.so*
cp "$LIBPNG_SRC/LICENSE" "$out/libpng-LICENSE.txt"
if [[ "$mode" == jit ]]; then
    dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" \
     -p:NetDot2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false
    cp "$w/build/bin/NetDot2D.Runtime/release/"*.{dll,json} "$out/"
    cp "$here/Tools/netdot2d" "$out/netdot2d"
else
    dotnet publish "$here/Runner" -c Release -r linux-x64 --artifacts-path "$w/aotbuild" \
     -p:NetDot2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false \
     -p:PublishAot=true -p:OptimizationPreference=Speed -o "$w/runtime"
    cp "$w/runtime/NetDot2D.Runtime" "$out/netdot2d"
fi
# Ship no generated source, shader source or debugging artifacts.
for asset in scene.json programs textures audio fonts; do
    if [[ -e "$w/pack/$asset" ]]; then cp -a "$w/pack/$asset" "$out/pack/"; fi
done
find "$out" -type f -printf '%s %P\n' | sort -n
