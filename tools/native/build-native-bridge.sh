#!/usr/bin/env bash
# A single NetDot2D library; SDL stays a separate shared library.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
output="$1"
sdl="$2"
: "${SDL_SRC:?SDL3 3.4.16 headers}"
cc="${CC:-cc}"
cxx="${CXX:-c++}"
mode="${NETDOT2D_NATIVE_DEPS:-system}"
for value in "${NETDOT2D_AUDIO:-OFF}" "${NETDOT2D_TEXT:-OFF}" "${NETDOT2D_MP3:-OFF}" "${NETDOT2D_JPEG:-OFF}" "${NETDOT2D_WEBP:-OFF}" "${NETDOT2D_SVG:-OFF}"; do
    [[ "$value" == ON || "$value" == OFF ]] || { echo "Native feature switches require ON or OFF" >&2; exit 2; }
done
png_src="$(realpath "${LIBPNG_SRC:-${NETDOT2D_GODOT_SRC:?Set LIBPNG_SRC or NETDOT2D_GODOT_SRC}/thirdparty/libpng}")"
src=("$root/src/native/gpu.c" "$root/src/native/window.c" "$root/src/native/png_codec.c" "$png_src"/png*.c)
flags=(-I"$SDL_SRC/include" -I"$png_src")
features=()
libs=()
case "$("$cc" -dumpmachine)" in
    x86_64-*) flags+=(-DPNG_INTEL_SSE); src+=("$png_src"/intel/{intel_init,filter_sse2_intrinsics}.c) ;;
    aarch64-*) flags+=(-DPNG_ARM_NEON_OPT=2); src+=("$png_src"/arm/{arm_init,filter_neon_intrinsics,palette_neon_intrinsics}.c) ;;
esac
work="$(mktemp -d)"
trap 'rm -rf -- "$work"' EXIT
if [[ ! -f "$png_src/pnglibconf.h" ]]; then
    cfg="$work"
    cp "$png_src/scripts/pnglibconf.h.prebuilt" "$cfg/pnglibconf.h"
    flags+=(-I"$cfg")
fi
if [[ "${NETDOT2D_AUDIO:-OFF}" == ON ]]; then
    src+=("$root/src/native/audio.c")
    if [[ "${NETDOT2D_MP3:-OFF}" == ON ]]; then flags+=(-DNETDOT2D_MP3); fi
fi
if [[ "${NETDOT2D_TEXT:-OFF}" == ON ]]; then
    features+=(text)
    src+=("$root/src/native/text.c")
fi
if [[ "${NETDOT2D_JPEG:-OFF}" == ON || "${NETDOT2D_WEBP:-OFF}" == ON || "${NETDOT2D_SVG:-OFF}" == ON ]]; then
    src+=("$root/src/native/image_codecs.c")
    if [[ "${NETDOT2D_JPEG:-OFF}" == ON ]]; then features+=(jpeg); flags+=(-DNETDOT2D_JPEG); fi
    if [[ "${NETDOT2D_WEBP:-OFF}" == ON ]]; then features+=(webp); flags+=(-DNETDOT2D_WEBP); fi
fi
linker=("$cc")
svg="${NETDOT2D_SVG:-OFF}"
native_cache="${NETDOT2D_NATIVE_CACHE:-$root/.netdot2d-cache/native-deps}"
if [[ "$svg" == ON ]]; then
    : "${NETDOT2D_GODOT_SRC:?Godot 4.8 RC2 source tree is required for ThorVG}"
    godot="$(realpath "$NETDOT2D_GODOT_SRC")"
    flags+=(-DNETDOT2D_SVG)
fi
case "$mode" in
    static)
        : "${NETDOT2D_GODOT_SRC:?Godot 4.8 RC2 source tree is required for static native dependencies}"
        godot="$(realpath "$NETDOT2D_GODOT_SRC")"
        vendor="$godot/thirdparty"
        if [[ "$svg" == ON ]]; then features+=(svg); fi
        archives="$(python3 "$root/tools/native/build-native-deps.py" "$godot" "$native_cache" "$png_src" "${features[@]}")"
        mapfile -t archive_list <<< "$archives"
        libs+=(-Wl,--start-group "${archive_list[@]}" -Wl,--end-group)
        flags+=(-I"$vendor/zlib" -I"$vendor/freetype/include" -I"$vendor/harfbuzz/src" -I"$vendor/libjpeg-turbo/src" -I"$vendor/libwebp/src")
        if [[ "${NETDOT2D_TEXT:-OFF}" == ON ]]; then linker=("$cxx" -static-libgcc -static-libstdc++); fi ;;
    system)
        libs+=(-lz)
        for feature in "${features[@]}"; do
            case "$feature" in
                text) read -r -a cf <<< "${NETDOT2D_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
                      read -r -a ll <<< "${NETDOT2D_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}" ;;
                jpeg) read -r -a cf <<< "$(pkg-config --cflags libjpeg)"
                      read -r -a ll <<< "$(pkg-config --libs libjpeg)" ;;
                webp) read -r -a cf <<< "$(pkg-config --cflags libwebp)"
                      read -r -a ll <<< "$(pkg-config --libs libwebp)" ;;
            esac
            flags+=("${cf[@]}"); libs+=("${ll[@]}")
        done
        if [[ "$svg" == ON ]]; then
            libs+=("$(python3 "$root/tools/native/build-native-deps.py" "$godot" "$native_cache" "$png_src" svg-only)")
        fi ;;
    *) echo "NETDOT2D_NATIVE_DEPS must be static or system" >&2; exit 2 ;;
esac
objects=()
for file in "${src[@]}"; do
    object="$work/$(basename "$file").o"
    "$cc" -fPIC -O2 -flto -ffunction-sections -fdata-sections "${flags[@]}" -c "$file" -o "$object"
    objects+=("$object")
done
if [[ "$svg" == ON ]]; then
    "$cxx" -std=c++17 -DTVG_STATIC -fPIC -O2 -flto -ffunction-sections -fdata-sections \
        -I"$godot/thirdparty/thorvg/inc" -c "$root/src/native/svg_codec.cpp" -o "$work/svg_codec.o"
    objects+=("$work/svg_codec.o")
    linker=("$cxx" -static-libgcc -static-libstdc++)
fi
"${linker[@]}" -shared -fPIC -O2 -flto -Wl,--no-undefined -Wl,--gc-sections \
    -Wl,-rpath,'$ORIGIN' -Wl,--version-script="$root/src/native/bridge.exports" -Wl,--exclude-libs,ALL \
    -L"$sdl" "${objects[@]}" "${libs[@]}" -lSDL3 -lm -pthread -o "$output"
