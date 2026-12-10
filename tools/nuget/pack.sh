#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
if [[ $# != 4 || ( "$1" != native && "$1" != managed ) ]]; then
    echo "Usage: $0 native FULL_LINUX_X64_BRIDGE_DIR LOCAL_FEED NATIVE_VERSION" >&2
    echo "       $0 managed LOCAL_FEED ENGINE_VERSION NATIVE_VERSION" >&2
    exit 2
fi

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
if [[ "$1" == native ]]; then
    bridge=$(cd "$2" && pwd)
    mkdir -p "$3"
    feed=$(cd "$3" && pwd)
    # Use an existing native release payload; packing never compiles C/C++.
    mkdir -p "$stage/assets/runtimes/linux-x64/native"
    cp -L "$bridge/libnetdot2d.so" "$bridge/libSDL3.so.0" "$stage/assets/runtimes/linux-x64/native/"
    cp -r "$bridge/licenses" "$stage/assets/licenses"
    project="$root/src/NativeBridge"
    version=$4
    properties=("-p:NetDot2DNativeAssets=$stage/assets")
else
    feed=$(cd "$2" && pwd)
    project="$root/src/Runtime"
    version=$3
    properties=("-p:NetDot2DNativeVersion=$4" -p:NetDot2DPackageEngine=true -p:NetDot2DAudio=true -p:NetDot2DText=true)
fi
dotnet pack "$project" -c Release -m:1 -p:UseSharedCompilation=false "-p:PackageVersion=$version" \
    "-p:RestoreSources=$feed" -o "$feed" --artifacts-path "$stage/build" "${properties[@]}"
