#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
source "$here/../../lib/runtime.sh"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
mkdir -p "$w/probe" "$w/inspect"
cp "$here/Fixture.cs" "$w/probe/"
cp "$here/Inspect.cs" "$w/inspect/Program.cs"
cat >"$w/inspect/Inspect.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
</Project>
XML
python3 "$here/Fixture.py" "$w/pack" "$w/scene-fixture.json"
check_pack_encode "$w/scene-fixture.json" "$w/pack/scene.ndb"
check_pack_encode "$w/scene-fixture.json" "$w/scene-repeat.ndb"
cmp "$w/pack/scene.ndb" "$w/scene-repeat.ndb"
for mode in full scene; do
    dotnet publish "$here/../../../src/Runtime" -c Release -r linux-x64 --self-contained --artifacts-path "$w/build-$mode" \
        --output "$w/$mode" -m:1 --disable-build-servers -p:PublishTrimmed=true -p:TrimMode=full \
        -p:NetDot2DPack="$w/pack" -p:NetDot2DProbeSources="$w/probe" -p:NetDot2DNodeProfile="$mode" \
        -p:NetDot2DText=true -p:NetDot2DAudio=true "$@" >"$w/$mode.log" 2>&1 || { cat "$w/$mode.log"; exit 1; }
done
dotnet run --project "$w/inspect/Inspect.csproj" -- "$w/full" "$w/scene"
if [[ "${NETDOT2D_PROFILE_RENDER:-0}" == "1" ]]; then
    dotnet run --project "$here/../../../tools/NetDot2D.Cli" -- dev shaders "$w/pack"
    for mode in full scene; do
        timeout 25 "$w/$mode/NetDot2D.Runtime" "$w/pack" "$w/$mode.ppm" | tee "$w/$mode.run"
        grep -Fq 'PASS programmatic control and packed nested option' "$w/$mode.run"
    done
    cmp "$w/full.ppm" "$w/scene.ppm"
fi
