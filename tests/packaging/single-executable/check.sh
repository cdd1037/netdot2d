#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
if [[ $# != 2 || $(uname -sm) != "Linux x86_64" ]]; then
    echo "Usage: $0 LOCAL_NUGET_FEED NATIVE_VERSION (Linux x64, .NET 10, Vulkan, FFmpeg)" >&2
    exit 2
fi
feed=$(cd "$1" && pwd)
native=$2
engine=0.2.0-singlelab.2
w=$(mktemp -d)
printf 'Single executable evidence: %s\n' "$w"
sources=(--source "$feed")
if [[ ${NETDOT2D_SINGLE_OFFLINE:-false} != true ]]; then sources+=(--source https://api.nuget.org/v3/index.json); fi
"$root/tools/nuget/pack.sh" managed "$feed" "$engine" "$native"
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/cli" -m:1 -p:UseSharedCompilation=false
cli="$w/cli/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
cli_run() { (cd "$root"; dotnet "$cli" "$@"); }
bridge="${NUGET_PACKAGES:-"$HOME/.nuget/packages"}/netdot2d.native/$native/runtimes/linux-x64/native/libnetdot2d.so"
mkdir "$w/game" "$w/consumer" "$w/dist" "$w/isolated-home"
cd "$w"
cat >game/Probe.cs <<'CS'
using System;
using Godot;

public sealed class Probe:Node2D
{
    [Export] public Texture2D? Icon;
    public override void _Ready()
    {
        if(Icon?.GetWidth()!=96)throw new InvalidOperationException("packed PNG binding failed");
        if(Godot.FileAccess.GetFileAsString("res://licenses/netdot2d-native/SDL3.txt").Length<100||
            Godot.FileAccess.GetFileAsString("res://licenses/fonts/OpenSans-OFL.txt").Length<100)
            throw new InvalidOperationException("embedded notices unavailable");
        var label=GetNode<Label>("Caption");
        if(label.GetThemeFont("font").GetStringSize(label.Text).X<=0)throw new InvalidOperationException("embedded font could not measure caption");
        var video=GetNode<VideoStreamPlayer>("Movie");
        if(!video.IsPlaying())throw new InvalidOperationException("video did not start");
        video.Finished+=()=>{Console.WriteLine("SINGLE OGV FINISHED");GetTree()!.Quit();};
    }
}
CS
cat >game/project.godot <<'GODOT'
config_version=5
[application]
config/name="NetDot2D single file experiment"
[display]
window/size/viewport_width=96
window/size/viewport_height=64
GODOT
cat >game/Entry.tscn <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="1"]
[ext_resource type="VideoStreamTheora" path="res://clip.ogv" id="2"]
[ext_resource type="Texture2D" path="res://icon.png" id="3"]

[node name="Entry" type="Node2D"]
script = ExtResource("1")
Icon = ExtResource("3")

[node name="Movie" type="VideoStreamPlayer" parent="."]
offset_right = 96.0
offset_bottom = 64.0
stream = ExtResource("2")
autoplay = true
expand = true

[node name="Caption" type="Label" parent="."]
offset_top = 24.0
offset_right = 93.0
offset_bottom = 53.0
text = "Embedded"
SCENE
ffmpeg -v error -f lavfi -i 'testsrc2=s=96x64:r=12:d=1' -f lavfi -i 'sine=f=997:r=44100:d=1' -c:v libtheora -c:a libvorbis game/clip.ogv
ffmpeg -v error -i game/clip.ogv -frames:v 1 -threads 1 game/icon.png
cli_run export "$w/game" res://Entry.tscn -o "$w/pack" --bridge "$bridge"
cli_run dev shaders "$w/pack"
cp game/Probe.cs pack/Bindings.g.cs consumer/
# Generated C# is only a build input, not a runtime asset.
rm pack/Bindings.g.cs
printf 'return NetDot2D.Runtime.Bindings.Run(args);\n' >consumer/Program.cs
cat >consumer/Game.csproj <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable>
    <RuntimeIdentifier>linux-x64</RuntimeIdentifier><SelfContained>true</SelfContained>
    <DebugType>none</DebugType><NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D" Version="[$engine]" /></ItemGroup>
</Project>
XML
for profile in jit aot; do
    mkdir "$profile"
    cp consumer/* "$profile/"
done
build() {
    local profile=$1; shift
    dotnet restore "$profile" "${sources[@]}" "$@"
    dotnet publish "$profile" -c Release --no-restore -m:1 -p:UseSharedCompilation=false -o "$w/loose-$profile" "$@"
}
jit=(-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true -p:NetDot2DTrimNodes=true)
aot=(-p:PublishAot=true -p:PublishTrimmed=true -p:NetDot2DTrimNodes=true)
if [[ -n ${NETDOT2D_AOT_CC:-} ]]; then aot+=("-p:CppCompilerAndLinker=$NETDOT2D_AOT_CC"); fi
build jit "${jit[@]}" >"$w/build-jit.log" 2>&1 & jit_build=$!
build aot "${aot[@]}" >"$w/build-aot.log" 2>&1 & aot_build=$!
wait "$jit_build" || { cat "$w/build-jit.log"; exit 1; }
wait "$aot_build" || { cat "$w/build-aot.log"; exit 1; }

# Preserve notice files from the published bridge even when the Native package
# supplies them as separate content (as the first public preview did).
native_notices="${NUGET_PACKAGES:-"$HOME/.nuget/packages"}/netdot2d.native/$native/licenses"
mkdir -p pack/licenses/netdot2d-native pack/licenses/fonts
cp "$native_notices/"*.txt pack/licenses/netdot2d-native/
if [[ -d loose-jit/licenses/netdot2d-native ]]; then
    cp loose-jit/licenses/netdot2d-native/*.txt pack/licenses/netdot2d-native/
fi
cp "$root/licenses/fonts/OpenSans-OFL.txt" pack/licenses/fonts/
cli_run dev pack bundle "$w/pack" "$w/game.ndpack"
for profile in jit aot; do
    mkdir "dist-$profile" "home-$profile"
    cli_run dev pack embed "$w/loose-$profile/Game" "$w/game.ndpack" "$bridge" "$w/dist-$profile/Game"
    test "$(find "dist-$profile" -type f -printf '%P\n')" = Game
done
run() {
    local home=$1; shift
    env -u XDG_CACHE_HOME -u DOTNET_BUNDLE_EXTRACT_BASE_DIR HOME="$home" SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy timeout 20 "$@"
}
for profile in jit aot; do
    run "$w/home-$profile" "$w/dist-$profile/Game" >"$profile.run"
    grep -Fxq 'SINGLE OGV FINISHED' "$profile.run"
    run "$w/home-$profile" "$w/dist-$profile/Game" capture "$w/dist-$profile/Game" "$w/$profile.ppm" --audio "$w/$profile.f32"
    so=$(find "home-$profile/.cache/NetDot2D-single-file" -name '*.so' -print -quit)
    test -n "$so"
    cmp "$so" "$bridge"
    test ! -d "$w/home-$profile/.net"
    test "$(find "home-$profile/.cache/NetDot2D-single-file" -type f | wc -l)" = 1
    test "$(find "dist-$profile" -type f -printf '%P\n')" = Game
done
cmp jit.ppm aot.ppm
cmp jit.f32 aot.f32
cmp home-jit/.cache/NetDot2D-single-file/*.so home-aot/.cache/NetDot2D-single-file/*.so
# A known external archive still overrides the embedded resources. It does not
# override the embedded native bridge and needs no loose native library.
run "$w/home-aot" "$w/dist-aot/Game" capture "$w/game.ndpack" "$w/external.ppm" --audio "$w/external.f32"
cmp aot.ppm external.ppm
cmp aot.f32 external.f32
printf 'not a pack' >bad.ndpack
if run "$w/home-jit" "$w/dist-jit/Game" "$w/bad.ndpack" >bad.log 2>&1; then
    echo 'The executable ignored a malformed explicit override.' >&2; exit 1
fi
grep -q 'unsupported NetDot2D resource archive' bad.log
python3 - <<'PY'
from array import array
from pathlib import Path
assert len(set(Path('aot.ppm').read_bytes()[-96*64*3:])) > 16
with open('aot.f32','rb') as f:
    a=array('f')
    a.frombytes(f.read())
assert max(a)>0.05
for p in ('loose-jit/Game','loose-aot/Game','game.ndpack','dist-jit/Game','dist-aot/Game'):
    print(f'{p}: {Path(p).stat().st_size} bytes')
PY
find home-aot/.cache/NetDot2D-single-file -type f -printf 'Extracted: %f (%s bytes)\n' | sort
echo 'PASS JIT and AOT use the same embedded bridge and stream the same PNG, font and OGV resources'
