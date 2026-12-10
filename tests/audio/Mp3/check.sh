#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "MP3 codec evidence: $w"
mkdir -p "$w"/{on,off,project}
for spec in "sine=frequency=997:sample_rate=44100:duration=0.08" "aevalsrc=0.18*sin(2*PI*997*t)|0.12*sin(2*PI*503*t):s=48000:d=12"; do
    if [[ "$spec" == sine* ]]; then name=short; encode=(-b:a 128k); else name=long; encode=(-q:a 2); fi
    ffmpeg -hide_banner -loglevel error -f lavfi -i "$spec" -codec:a libmp3lame "${encode[@]}" "$w/$name.mp3"
done
# These checks need two distinct bridges and strip their local products.
NETDOT2D_TEST_BRIDGE_DIR= NETDOT2D_MP3=ON check_build_bridge "$w/on" audio
NETDOT2D_TEST_BRIDGE_DIR= NETDOT2D_MP3=OFF check_build_bridge "$w/off" audio
if readelf -d "$w/on/libnetdot2d.so" | grep -Ei 'NEEDED.*(mpg123|mp3lame|dr_mp3)'; then exit 1; fi
if nm -D "$w/off/libnetdot2d.so" | grep 's2_mp3_'; then exit 1; fi
cp "$root/tests/audio/Mp3/Probe.cs.in" "$w/project/Probe.cs"
cat >"$w/project/Probe.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><OutputType>Exe</OutputType><AllowUnsafeBlocks>true</AllowUnsafeBlocks><DefineConstants>NETDOT2D_AUDIO</DefineConstants></PropertyGroup>
  <ItemGroup><Compile Include="$root/src/Runtime/Audio/Mp3Decoder.cs" /></ItemGroup>
</Project>
XML
dotnet build "$w/project/Probe.csproj" -c Release -m:1 -p:UseSharedCompilation=false -o "$w/out"
for mode in off on; do
    if [[ "$mode" == off ]]; then second=off; else second="$w/long.mp3"; fi
    (check_runtime_path "$w/$mode"; dotnet "$w/out/Probe.dll" "$w/short.mp3" "$second")
done
for mode in off on; do
    strip --strip-unneeded "$w/$mode/libnetdot2d.so"
    printf 'Bridge (MP3 %s): %s bytes\n' "$mode" "$(stat -c %s "$w/$mode/libnetdot2d.so")"
done
