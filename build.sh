#!/usr/bin/env bash
# One publish entry. Profiles select features from this same source tree.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
profile="${1:-full}"
mode="${3:-aot}"
if [[ "$mode" == jit && "$profile" =~ ^(full|silent|core)$ ]]; then
    w="$here/.slim-cache/$profile"; mkdir -p "$w"
    out="$(realpath -m "${2:-$w/run}")"
elif [[ "$mode" == aot ]]; then
    w="$(mktemp -d)"
    out="$(realpath -m "${2:-$here/dist/$profile}")"
else
    echo "Usage: $0 full|silent|core [OUTPUT] [aot|jit]" >&2; exit 2
fi
: "${GODOT:?Official Godot 4.8 RC2 .NET executable}"
: "${SDL_SRC:?SDL3 3.4.16 headers}"
GODOT="$(realpath "$GODOT")"
if [[ "$mode" == aot || "$out" != "$w/run" ]]; then
    if [[ -e "$out" ]] && [[ -n "$(ls -A "$out")" ]]; then echo "Output must be empty: $out" >&2; exit 2; fi
fi
echo "Build workspace: $w"
mkdir -p "$out/pack"
for dir in GodotDemo Contract; do python3 "$here/Tools/sync.py" "$here/$dir" "$w/$dir"; done
project="$w/GodotDemo"
flags=(); libs=(gpu); text=0
case "$profile" in
  full)
    scene=Mainline; : "${SDL_BUILD_AUDIO:?Build SDL with SLIM_AUDIO=ON}"
    sdl="$SDL_BUILD_AUDIO"; flags=(-p:Slim2DAudio=true -p:Slim2DText=true); libs+=(audio); text=1 ;;
  silent)
    scene=TextMain; : "${SDL_BUILD_SILENT:?Build SDL with SLIM_AUDIO=OFF}"
    sdl="$SDL_BUILD_SILENT"; flags=(-p:Slim2DText=true); text=1 ;;
  core)
    scene=ShaderMain; : "${SDL_BUILD_SILENT:?Build SDL with SLIM_AUDIO=OFF}"
    sdl="$SDL_BUILD_SILENT" ;;
  *) echo "Usage: $0 [full|silent|core] OUTPUT" >&2; exit 2 ;;
esac
dotnet build "$project/Demo.csproj" -m:1 -p:UseSharedCompilation=false
timeout 90 "$GODOT" --headless --path "$project" --editor --import >"$w/import.log" 2>&1
pack="$(mktemp -d "$w/scan.XXXXXX")"
trap 'rm -rf "$pack"' EXIT
"$GODOT" --headless --path "$project" res://Export.tscn -- "res://$scene.tscn" "$pack"
python3 "$here/Tools/compile.py" "$pack"
python3 "$here/Tools/sync.py" "$pack" "$w/pack"
for n in "${libs[@]}"; do
    "${CC:-cc}" -shared -fPIC -O2 -Wl,-rpath,'$ORIGIN' -I"$SDL_SRC/include" -L"$sdl" \
        "$here/Native/$n.c" -lSDL3 -o "$out/libslim2d_$n.so"
done
if ((text)); then
    read -ra cf <<< "${SLIM_TEXT_CFLAGS:-$(pkg-config --cflags freetype2 harfbuzz)}"
    read -ra ll <<< "${SLIM_TEXT_LIBS:-$(pkg-config --libs freetype2 harfbuzz)}"
    "${CC:-cc}" -shared -fPIC -O2 "${cf[@]}" "$here/Native/text.c" "${ll[@]}" -o "$out/libslim2d_text.so"
fi
cp -L "$sdl/libSDL3.so.0" "$out/"; strip --strip-unneeded "$out/"*.so*
if [[ "$mode" == jit ]]; then
    dotnet build "$here/Runner" -c Release --artifacts-path "$w/build" \
     -p:Slim2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false
    cp "$w/build/bin/Slim2D.Runner/release/"*.{dll,json} "$out/"
else
    dotnet publish "$here/Runner" -c Release -r linux-x64 --artifacts-path "$w/aotbuild" \
     -p:Slim2DPack="$w/pack" "${flags[@]}" -m:1 -p:UseSharedCompilation=false \
     -p:PublishAot=true -p:OptimizationPreference=Speed -o "$w/runtime"
    cp "$w/runtime/Slim2D.Runner" "$out/"
fi
# Ship no generated source, shader source or debugging artifacts.
for asset in scene.json programs textures audio fonts; do
    if [[ -e "$w/pack/$asset" ]]; then cp -a "$w/pack/$asset" "$out/pack/"; fi
done
find "$out" -type f -printf '%s %P\n' | sort -n
