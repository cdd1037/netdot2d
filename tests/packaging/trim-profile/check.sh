#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
if [[ $# != 2 ]]; then
    echo "Usage: $0 NUGET_FEED NATIVE_VERSION (Linux x64, .NET 10, Vulkan)" >&2
    exit 2
fi
feed=$(cd "$1" && pwd)
native=$2
engine=0.2.0-trimlab.4
w=$(mktemp -d)
echo "Packed node trim evidence: $w"
# For offline runs, put the matching .NET host/runtime/linker packs in the local feed.
sources=(--source "$feed")
if [[ ${NETDOT2D_TRIM_OFFLINE:-false} != true ]]; then
    sources+=(--source https://api.nuget.org/v3/index.json)
fi
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
"$root/tools/nuget/pack.sh" managed "$feed" "$engine" "$native"
sha256sum "$feed/NetDot2D.$engine.nupkg"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
dotnet build "$here/metadata/Inspect.csproj" --artifacts-path "$w/meta" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
inspect="$w/meta/bin/Inspect/debug/Inspect.dll"
native_cache=${NUGET_PACKAGES:-"$HOME/.nuget/packages"}
bridge="$native_cache/netdot2d.native/$native/runtimes/linux-x64/native/libnetdot2d.so"
mkdir "$w/project"
cp "$here/fixture/"*.tscn "$here/fixture/project.godot" "$w/project/"
for f in "$here/fixture/"*.in; do
    target=${f##*/}
    cp "$f" "$w/project/${target%.in}"
done

bake() {
    local name=$1 project=$2 scene=$3
    dotnet "$cli" export "$project" "$scene" -o "$w/pack-$name" --bridge "$bridge"
    dotnet "$cli" dev shaders "$w/pack-$name"
    dotnet "$cli" dev pack bundle "$w/pack-$name" "$w/$name.ndpack"
}
bake plain "$w/project" res://Entry.tscn
bake rich "$w/project" res://RichEntry.tscn
bake demo "$root/samples" res://scenes/Mainline.tscn

publish() {
    local variant=$1 pack=$2 trim=$3 profile=$4 defines=${5:-} p="$w/$1"
    mkdir "$p"
    cp "$w/pack-$pack/Bindings.g.cs" "$p/"
    if [[ $pack == demo ]]; then
        cp -a "$root/samples/scripts" "$p/"
        rm -rf "$p/scripts/verification"
    else
        cp "$w/project/GameProbe.cs" "$p/"
        if [[ $pack == rich ]]; then cp "$w/project/Caption.cs" "$p/"; fi
    fi
    local config="" flags=()
    if [[ $profile == scene ]]; then
        if [[ $pack == demo ]]; then
            config='<NetDot2DTrimNodes>true</NetDot2DTrimNodes><PublishTrimmed>true</PublishTrimmed>'
        else
            flags=(-p:NetDot2DTrimNodes=true -p:PublishTrimmed=true)
        fi
    elif [[ $trim == true ]]; then
        config='<PublishTrimmed>true</PublishTrimmed><TrimMode>full</TrimMode>'
    fi
    echo 'return NetDot2D.Runtime.Bindings.Run(args);' >"$p/Program.cs"
    cat >"$p/Game.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable><RuntimeIdentifier>linux-x64</RuntimeIdentifier><SelfContained>true</SelfContained>
    $config<DefineConstants>$defines</DefineConstants>
    <DebugType>none</DebugType><NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D" Version="[$engine]" /></ItemGroup>
</Project>
XML
    dotnet restore "$p" "${sources[@]}" "${flags[@]}"
    dotnet publish "$p" -c Release --no-restore -m:1 -p:UseSharedCompilation=false "${flags[@]}" -o "$w/out-$variant"
    local mode=(--probe scenes)
    if [[ $pack == demo ]]; then mode=(--size 320x200); fi
    timeout 20 "$w/out-$variant/Game" capture "$w/$pack.ndpack" "$w/$variant.ppm" "${mode[@]}" >"$w/$variant.log"
    dotnet "$inspect" "$w/out-$variant/NetDot2D.Compatibility.dll" "$w/out-$variant/NetDot2D.Runtime.dll" >"$w/$variant.types"
    cmp "$bridge" "$w/out-$variant/libnetdot2d.so"
}
publish full plain false full
publish plain-keep plain true full
publish plain-slim plain true scene
publish tree-slim plain true scene TREE
publish rich-slim rich true scene
publish demo-keep demo true full
publish demo-slim demo true scene

grep -Fxq 'PACK LABEL OK' "$w/plain-slim.log"
# With no properties, the game ships the original, untrimmed assemblies.
for dll in NetDot2D.Compatibility.dll NetDot2D.Runtime.dll; do
    cmp "$native_cache/netdot2d/$engine/lib/net10.0/$dll" "$w/out-full/$dll"
done
grep -q '^Godot.Tree methods=' "$w/plain-keep.types"
if grep -Eq '^Godot.(Tree|RichTextLabel) methods=' "$w/plain-slim.types"; then
    echo "Unused Tree or RichTextLabel survived trimming" >&2
    exit 1
fi
grep -q '^Godot.Tree methods=' "$w/tree-slim.types"
grep -Fxq 'DYNAMIC TREE OK' "$w/tree-slim.log"
grep -Fxq 'RICH STATE OK' "$w/rich-slim.log"
cmp "$w/full.ppm" "$w/plain-keep.ppm"
cmp "$w/plain-keep.ppm" "$w/plain-slim.ppm"
cmp "$w/demo-keep.ppm" "$w/demo-slim.ppm"
for variant in full plain-keep plain-slim tree-slim rich-slim demo-keep demo-slim; do
    echo "$variant"
    cat "$w/$variant.types"
done
echo 'PASS same prebuilt packages, unused nodes trimmed, direct construction and scripted packed properties retained'
