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
mode_deps="${NETDOT2D_NATIVE_DEPS:-static}"
if [[ "$mode_deps" == static ]]; then : "${NETDOT2D_GODOT_SRC:?Godot 4.8 RC2 source tree (see README.md)}"; fi
GODOT="$(realpath "$GODOT")"
if [[ "$mode" == aot || "$out" != "$w/run" ]]; then
    if [[ -e "$out" ]] && [[ -n "$(ls -A "$out")" ]]; then echo "Output must be empty: $out" >&2; exit 2; fi
fi
echo "Build workspace: $w"
mkdir -p "$out"
"$here/tools/build/stage-sample.sh" "$w"
project="$w/GodotDemo"
flags=(); audio=OFF; text=OFF
case "$profile" in
    full)   scene=Mainline; audio=ON; text=ON ;;
    silent) scene=TextMain; text=ON ;;
    core)   scene=ShaderMain ;;
esac
if [[ "$audio" == ON ]]; then
    sdl="${SDL_BUILD_AUDIO:?Build SDL with NETDOT2D_AUDIO=ON}"
    flags+=(-p:NetDot2DAudio=true)
else
    sdl="${SDL_BUILD_SILENT:?Build SDL with NETDOT2D_AUDIO=OFF}"
fi
if [[ "$text" == ON ]]; then flags+=(-p:NetDot2DText=true); fi
dotnet build "$project/NetDot2D.Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$project" --editor --import >"$w/import.log" 2>&1
pack="$(mktemp -d "$w/scan.XXXXXX")"
"$GODOT" --headless --path "$project" res://export/Export.tscn -- "res://scenes/$scene.tscn" "$pack"
python3 "$here/tools/shaders/compile.py" "$pack"
python3 "$here/tools/build/sync.py" "$pack" "$w/pack"
NETDOT2D_NATIVE_DEPS="$mode_deps" NETDOT2D_AUDIO="$audio" NETDOT2D_TEXT="$text" \
    "$here/tools/native/build-native-bridge.sh" "$out/libnetdot2d.so" "$sdl"
cp -L "$sdl/libSDL3.so.0" "$out/"
strip --strip-unneeded "$out/libnetdot2d.so" "$out/libSDL3.so.0"

licenses="$pack/licenses"
mkdir -p "$licenses"
png_src="${LIBPNG_SRC:-${NETDOT2D_GODOT_SRC:?Set LIBPNG_SRC or NETDOT2D_GODOT_SRC}/thirdparty/libpng}"
cp "$SDL_SRC/LICENSE.txt" "$licenses/SDL3.txt"
cp "$png_src/LICENSE" "$licenses/libpng.txt"
if [[ "$mode_deps" == static ]]; then
    vendor="$NETDOT2D_GODOT_SRC/thirdparty"
    cp "$vendor/zlib/LICENSE" "$licenses/zlib.txt"
    if [[ "$text" == ON ]]; then
        cp "$vendor/harfbuzz/COPYING" "$licenses/harfbuzz.txt"
        cp "$vendor/freetype/FTL.TXT" "$licenses/freetype.txt"
        cp "$vendor/brotli/LICENSE" "$licenses/brotli.txt"
    fi
    if [[ "${NETDOT2D_JPEG:-OFF}" == ON ]]; then
        cp "$vendor/libjpeg-turbo/LICENSE.md" "$licenses/libjpeg-turbo.txt"
        cp "$vendor/libjpeg-turbo/README.ijg" "$licenses/libjpeg-ijg.txt"
    fi
    if [[ "${NETDOT2D_WEBP:-OFF}" == ON ]]; then cp "$vendor/libwebp/COPYING" "$licenses/libwebp.txt"; fi
fi
if [[ "${NETDOT2D_SVG:-OFF}" == ON ]]; then
    cp "$NETDOT2D_GODOT_SRC/thirdparty/thorvg/LICENSE" "$licenses/thorvg.txt"
fi
if [[ "$audio" == ON && "${NETDOT2D_MP3:-OFF}" == ON ]]; then
    cp "$here/src/native/vendor/dr_mp3-LICENSE.txt" "$licenses/"
fi
python3 "$here/tools/build/sync.py" "$licenses" "$out/licenses"
if [[ "$mode" == jit ]]; then
    dotnet build "$here/src/Runtime" -c Release --artifacts-path "$w/build" \
     -p:NetDot2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false
    cp "$w/build/bin/NetDot2D.Runtime/release/"*.{dll,json} "$out/"
    cp "$here/tools/build/netdot2d" "$out/netdot2d"
else
    dotnet publish "$here/src/Runtime" -c Release -r linux-x64 --artifacts-path "$w/aotbuild" \
     -p:NetDot2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false \
     -p:PublishAot=true -p:OptimizationPreference=Speed -o "$w/runtime"
    cp "$w/runtime/NetDot2D.Runtime" "$out/netdot2d"
fi
# Ship no generated source, shader source or debugging artifacts.
python3 "$here/tools/build/sync.py" "$w/pack" "$out/pack" scene.json programs textures audio fonts
find "$out" -type f -printf '%s %P\n' | sort -n
