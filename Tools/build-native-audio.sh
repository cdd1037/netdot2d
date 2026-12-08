#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
output="$1"
sdl="$2"
: "${SDL_SRC:?SDL3 3.4.16 headers}"
options=()
case "${NETDOT2D_MP3:-OFF}" in
    ON) options+=(-DNETDOT2D_MP3) ;;
    OFF) ;;
    *) echo "NETDOT2D_MP3 must be ON or OFF" >&2; exit 2 ;;
esac
"${CC:-cc}" -shared -fPIC -O2 -Wl,-rpath,'$ORIGIN' -I"$SDL_SRC/include" -L"$sdl" \
    "${options[@]}" "$root/Native/audio.c" -lSDL3 -lm -o "$output"
