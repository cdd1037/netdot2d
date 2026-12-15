#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
if [[ $# != 4 || ( "$1" != native && "$1" != native-assets && "$1" != managed ) ]]; then
    echo "Usage: $0 native FULL_LINUX_X64_BRIDGE_DIR LOCAL_FEED NATIVE_VERSION" >&2
    echo "       $0 native-assets EMBEDDED_SDL_ASSET_ROOT LOCAL_FEED NATIVE_VERSION" >&2
    echo "       $0 managed LOCAL_FEED ENGINE_VERSION NATIVE_VERSION" >&2
    exit 2
fi

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
fail() { echo "$*" >&2; exit 2; }
require_file() { [[ -f "$1" && -s "$1" ]] || fail "Missing or empty native package asset: $1"; }

if [[ "$1" == native || "$1" == native-assets ]]; then
    assets=$(cd "$2" && pwd)
    # Use a prebuilt native release payload; packing never compiles C/C++.
    if [[ "$1" == native ]]; then
        bridge=$assets
        assets="$stage/assets"
        dest="$assets/runtimes/linux-x64/native"
        mkdir -p "$dest"
        require_file "$bridge/libnetdot2d.so"
        cp -L "$bridge/libnetdot2d.so" "$dest/"
        if [[ -e "$bridge/libSDL3.so.0" || -L "$bridge/libSDL3.so.0" ]]; then
            require_file "$bridge/libSDL3.so.0"
            cp -L "$bridge/libSDL3.so.0" "$dest/"
        fi
        require_file "$bridge/licenses/SDL3.txt"
        cp -rL "$bridge/licenses" "$assets/licenses"
    else
        shopt -s nullglob dotglob
        runtimes=("$assets"/runtimes/*)
        (( ${#runtimes[@]} )) || fail "No runtime directories under $assets/runtimes"
        for runtime in "${runtimes[@]}"; do
            case "${runtime##*/}" in
                linux-x64|linux-arm64) lib=libnetdot2d.so ;;
                win-x64|win-arm64) lib=netdot2d.dll ;;
                osx-x64|osx-arm64) lib=libnetdot2d.dylib ;;
                *) fail "Unsupported runtime directory: $runtime" ;;
            esac
            require_file "$runtime/native/$lib"
            entries=("$runtime"/*)
            files=("$runtime"/native/*)
            [[ ${#entries[@]} == 1 && ${#files[@]} == 1 ]] ||
                fail "Expected only native/$lib in $runtime (SDL must be embedded)"
        done
        for license in "$assets"/licenses/*; do
            [[ "$license" == *.txt ]] || fail "Expected a license .txt file: $license"
            require_file "$license"
        done
        shopt -u nullglob dotglob
    fi
    require_file "$assets/licenses/SDL3.txt"
    mkdir -p "$3"
    feed=$(cd "$3" && pwd)
    project="$root/src/NativeBridge"
    version=$4
    notice="$stage/THIRD-PARTY-NOTICES.txt"
    {
        printf 'NetDot2D.Native distribution: third-party notices\n'
        for source in "$assets"/licenses/*.txt; do
            printf '\n===== %s =====\n\n' "${source##*/}"
            cat "$source"
            printf '\n'
        done
    } >"$notice"
    properties=("-p:NetDot2DNativeAssets=$assets" "-p:NetDot2DNativeNotice=$notice")
else
    feed=$(cd "$2" && pwd)
    project="$root/src/Runtime"
    version=$3
    printf '%s\n' "$4" > "$stage/native-version.txt"
    # One build supplies the optional command-line tool and the game exporter.
    dotnet pack "$root/tools/NetDot2D.Cli" -c Release -m:1 -p:UseSharedCompilation=false \
        "-p:PackageVersion=$version" -p:UseAppHost=false -o "$feed" --artifacts-path "$stage/tool-build"
    exporter="$stage/tool-build/bin/NetDot2D.Cli/release"
    properties=("-p:NetDot2DPackageExporter=$exporter" "-p:NetDot2DPackageNativeVersionFile=$stage/native-version.txt" "-p:NetDot2DNativeVersion=$4" -p:NetDot2DPackageEngine=true -p:NetDot2DAudio=true -p:NetDot2DText=true)
fi
dotnet pack "$project" -c Release -m:1 -p:UseSharedCompilation=false "-p:PackageVersion=$version" \
    "-p:RestoreAdditionalProjectSources=$feed" -o "$feed" --artifacts-path "$stage/build" "${properties[@]}"
