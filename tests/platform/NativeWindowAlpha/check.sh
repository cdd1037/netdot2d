#!/usr/bin/env bash
# Requires a desktop session on the target system and a matching rebuilt native bridge.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
case "${1:-}" in
    metal) rid=osx-arm64 ;;
    d3d12) rid=win-x64 ;;
    vulkan) rid=linux-x64 ;;
    *) echo "Usage: $0 metal|d3d12|vulkan" >&2; exit 2 ;;
esac
: "${NETDOT2D_TEST_BRIDGE_DIR:?Point to the directory containing the rebuilt target bridge}"
case "${SDL_VIDEODRIVER:-}" in
    dummy|offscreen) echo "A desktop SDL video driver is required." >&2; exit 2 ;;
esac
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir "$w/project"
cp "$here"/{AlphaProbe.cs,Main.tscn,project.godot} "$w/project/"
work="$w"
if command -v cygpath >/dev/null; then
    work=$(cygpath -m "$w")
    root=$(cygpath -m "$root")
fi
cat >"$w/project/Game.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$root/src/NetDot2D.Game.props" />
</Project>
PROJECT
dotnet publish "$work/project/Game.csproj" -c Release -r "$rid" -p:UseAppHost=false --self-contained false \
    "-p:NetDot2DNativeDir=$NETDOT2D_TEST_BRIDGE_DIR" "-p:NetDot2DPublishBackend=$1" -o "$work/game"
dotnet "$work/game/Game.dll"
