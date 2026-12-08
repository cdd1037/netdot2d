#!/usr/bin/env bash
# Use an isolated X11 display (for example Xvfb) with a fullscreen mode.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
: "${SDL_SRC:?SDL3 source tree}"
: "${SDL_BUILD_AUDIO:?SDL3 library directory}"
: "${DISPLAY:?Isolated X11 DISPLAY}"
w=$(mktemp -d)
trap 'rm -rf -- "$w"' EXIT
"${CC:-cc}" -O2 -I"$SDL_SRC/include" "$here/Probe.c" "$here/../../../src/native/window.c" -L"$SDL_BUILD_AUDIO" -lSDL3 -o "$w/probe"
SDL_VIDEODRIVER=x11 LD_LIBRARY_PATH="$SDL_BUILD_AUDIO${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" "$w/probe"
