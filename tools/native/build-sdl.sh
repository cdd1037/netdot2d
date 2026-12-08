#!/usr/bin/env bash
# Linux: install Vulkan loader/driver and X11 development headers system-side before building.
# Usage: ./tools/native/build-sdl.sh /path/to/verified/SDL3-3.4.16 /path/to/build
set -euo pipefail
cmake -S "$1" -B "$2" -DCMAKE_BUILD_TYPE=Release \
 -DSDL_SHARED=ON -DSDL_STATIC=OFF -DSDL_TEST_LIBRARY=OFF -DSDL_TESTS=OFF \
 -DSDL_AUDIO="${NETDOT2D_AUDIO:-OFF}" -DSDL_ALSA=ON -DSDL_CAMERA=OFF -DSDL_JOYSTICK=OFF -DSDL_HAPTIC=OFF \
 -DSDL_SENSOR=OFF -DSDL_RENDER=OFF -DSDL_POWER=OFF -DSDL_DIALOG="${NETDOT2D_DIALOG:-ON}" \
 -DSDL_WAYLAND=OFF -DSDL_X11=ON -DSDL_VULKAN=ON -DSDL_GPU=ON \
 -DSDL_OPENGL=OFF -DSDL_OPENGLES=OFF -DSDL_X11_XTEST=OFF
cmake --build "$2" --parallel "${JOBS:-4}"
