#!/usr/bin/env bash
# Build the always-shipped SDL bridge and its bundled libpng codec.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
output="$1"
sdl="$2"
: "${SDL_SRC:?SDL3 3.4.16 headers}"
: "${LIBPNG_SRC:?Path to extracted libpng source (see README.md)}"
cc="${CC:-cc}"
png_src="$(realpath "$LIBPNG_SRC")"
src=("$png_src"/png*.c)
flags=(-I"$png_src")
case "$("$cc" -dumpmachine)" in
    x86_64-*)
        flags+=(-DPNG_INTEL_SSE)
        src+=("$png_src"/intel/{intel_init,filter_sse2_intrinsics}.c) ;;
    aarch64-*)
        flags+=(-DPNG_ARM_NEON_OPT=2)
        src+=("$png_src"/arm/{arm_init,filter_neon_intrinsics,palette_neon_intrinsics}.c) ;;
esac
if [[ ! -f "$png_src/pnglibconf.h" ]]; then
    cfg="$(mktemp -d)"
    trap 'rm -rf -- "$cfg"' EXIT
    cp "$png_src/scripts/pnglibconf.h.prebuilt" "$cfg/pnglibconf.h"
    flags+=(-I"$cfg")
fi
"$cc" -shared -fPIC -O2 -flto -Wl,-rpath,'$ORIGIN' -Wl,--version-script="$root/Native/bridge.exports" \
    -I"$SDL_SRC/include" -L"$sdl" "${flags[@]}" "$root/Native/gpu.c" "$root/Native/png_codec.c" \
    "${src[@]}" -lSDL3 -lz -lm -o "$output"
