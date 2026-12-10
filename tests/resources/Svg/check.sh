#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "SVG codec evidence: $w"
mkdir -p "$w/project"
# These checks need two distinct bridges and strip their local products.
NETDOT2D_TEST_BRIDGE_DIR= NETDOT2D_SVG=OFF check_build_bridge "$w/off"
NETDOT2D_TEST_BRIDGE_DIR= NETDOT2D_SVG=ON check_build_bridge "$w/on"
! nm -D "$w/off/libnetdot2d.so" | grep -q 's2_svg_decode' || exit 1
! readelf -d "$w/on/libnetdot2d.so" | grep -Ei 'NEEDED.*(thorvg|stdc\+\+)' || exit 1
cp "$root/tests/resources/Svg/Probe.cs.in" "$w/project/Probe.cs"
cat >"$w/project/Probe.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup><ProjectReference Include="$root/src/Compatibility/NetDot2D.Compatibility.csproj" /></ItemGroup>
</Project>
XML
dotnet build "$w/project/Probe.csproj" -c Release -m:1 -p:UseSharedCompilation=false -o "$w/out"
for mode in off on; do
    (check_runtime_path "$w/$mode"; dotnet "$w/out/Probe.dll" "$mode" "$w")
    strip --strip-unneeded "$w/$mode/libnetdot2d.so"
    printf 'Bridge (SVG %s): %s bytes\n' "$mode" "$(stat -c %s "$w/$mode/libnetdot2d.so")"
done
