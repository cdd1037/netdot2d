#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
if [[ $# != 1 ]]; then echo "Usage: $0 FULL_LINUX_X64_BRIDGE_DIR" >&2; exit 2; fi
bridge=$(cd "$1" && pwd)
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
p="$w/project"
mkdir -p "$p" "$w/sdk-only"
ln -s "$(command -v dotnet)" "$w/sdk-only/dotnet"
export NUGET_PACKAGES="$w/nuget"
native=0.1.0-smoke.1
engine=0.1.0-smoke.2
"$root/tools/nuget/pack.sh" native "$bridge" "$w/feed" "$native"
"$root/tools/nuget/pack.sh" managed "$w/feed" "$engine" "$native"

python3 - "$w/feed" "$engine" "$native" "$bridge" <<'PYTEST'
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile
import sys

feed, engine, native, bridge = sys.argv[1:]
with ZipFile(Path(feed) / f'NetDot2D.{engine}.nupkg') as z:
    assert {n for n in z.namelist() if n.startswith('lib/')} == {
        'lib/net10.0/NetDot2D.Contract.dll', 'lib/net10.0/NetDot2D.Compatibility.dll', 'lib/net10.0/NetDot2D.Runtime.dll'
    }
    assert not any(n.startswith('runtimes/') for n in z.namelist())
    assert 'build/NetDot2D.targets' in z.namelist()
    assert {n for n in z.namelist() if n.startswith('analyzers/')} == {
        'analyzers/dotnet/cs/NetDot2D.SourceGenerators.dll'
    }
    assert 'build/NetDot2D.SourceGenerators.dll' not in z.namelist()
    deps = ElementTree.fromstring(z.read('NetDot2D.nuspec')).findall('.//{*}dependency')
    assert [(d.attrib['id'], d.attrib['version']) for d in deps] == [('NetDot2D.Native', f'[{native}]')]
with ZipFile(Path(feed) / f'NetDot2D.Native.{native}.nupkg') as z:
    assert 'lib/net10.0/NetDot2D.Native.dll' in z.namelist()
    assert 'licenses/SDL3.txt' in z.namelist()
    assert b'===== SDL3.txt =====' in z.read('THIRD-PARTY-NOTICES.txt')
    assets = {'runtimes/linux-x64/native/libnetdot2d.so'}
    if (Path(bridge) / 'libSDL3.so.0').is_file():
        assets.add('runtimes/linux-x64/native/libSDL3.so.0')
    assert {n for n in z.namelist() if n.startswith('runtimes/')} == assets
PYTEST

cat >"$p/Probe.cs" <<'CS'
using System;
using Godot;

public sealed partial class Probe : Node2D
{
    [Signal] public delegate void PackageSignalEventHandler(int value);
    [Export] public int Marker = -1;
    [Export] public Texture2D? Icon;
    public override void _Ready()
    {
        if(Marker!=42||Icon?.GetWidth()!=96)throw new InvalidOperationException("Exported fields were not bound");
        int seen=0;
        PackageSignal+=value=>seen=value;
        EmitSignal(SignalName.PackageSignal, Marker);
        if(seen!=42)throw new InvalidOperationException("Packaged signal generator failed");
        var video=GetNode<VideoStreamPlayer>("Movie");
        if(!video.IsPlaying())throw new InvalidOperationException("Autoplay did not start");
        video.Finished+=()=>{Console.WriteLine("PACKAGE VIDEO FINISHED");GetTree()!.Quit();};
    }
}
CS
cat >"$p/project.godot" <<'GODOT'
config_version=5
[display]
window/size/viewport_width=96
window/size/viewport_height=64
GODOT
ffmpeg -v error -f lavfi -i 'testsrc2=s=96x64:r=12:d=1' -f lavfi -i 'sine=f=997:r=44100:d=1' -c:v libtheora -c:a libvorbis "$p/clip.ogv"
ffmpeg -v error -i "$p/clip.ogv" -frames:v 1 -threads 1 "$p/icon.png"
cat >"$p/Entry.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="1"]
[ext_resource type="VideoStreamTheora" path="res://clip.ogv" id="2"]
[ext_resource type="Texture2D" path="res://icon.png" id="3"]
[node name="Entry" type="Node2D"]
script = ExtResource("1")
Marker = 42
Icon = ExtResource("3")
[node name="Movie" type="VideoStreamPlayer" parent="."]
offset_right = 96.0
offset_bottom = 64.0
stream = ExtResource("2")
autoplay = true
expand = true
SCENE
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
dotnet "$cli" export "$p" res://Entry.tscn -o "$w/pack" --bridge "$bridge/libnetdot2d.so"
dotnet "$cli" dev shaders "$w/pack"
dotnet "$cli" dev pack bundle "$w/pack" "$w/game.ndpack"

mkdir "$w/consumer"
cp "$p/Probe.cs" "$w/pack/Bindings.g.cs" "$w/consumer/"
cat >"$w/consumer/Consumer.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
  <PropertyGroup><NetDot2DAutoEntryPoint>false</NetDot2DAutoEntryPoint></PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D" Version="[$engine]" /></ItemGroup>
</Project>
XML
cat >"$w/consumer/Program.cs" <<'CS'
return NetDot2D.Runtime.Bindings.Run(args);
CS

export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy
grep_bin=$(command -v grep)
# The build/run phase can see dotnet but not cmake, cc, c++, ninja or ffmpeg.
# The app has no source project references or manual native DLL copies.
(
    export PATH="$w/sdk-only"
    dotnet publish "$w/consumer" -r linux-x64 --self-contained false -o "$w/publish" -m:1 \
        -p:UseSharedCompilation=false "-p:RestoreSources=$w/feed"
    test ! -e "$w/publish/THIRD-PARTY-NOTICES.txt"
    test ! -e "$w/publish/licenses"
    dotnet publish "$w/consumer" -r linux-x64 --self-contained false -o "$w/publish-notices" -m:1 \
        -p:NetDot2DIncludeNotices=true -p:UseSharedCompilation=false "-p:RestoreSources=$w/feed"
    "$grep_bin" -Fq '===== SDL3.txt =====' "$w/publish-notices/THIRD-PARTY-NOTICES.txt"
    dotnet "$w/publish/Consumer.dll" capture "$w/game.ndpack" "$w/frame.ppm" --audio "$w/mix.f32"
    # Contributors can rebuild the managed engine against the same native package.
    dotnet build "$root/src/Runtime" --artifacts-path "$w/contributor" -m:1 -p:UseSharedCompilation=false \
        "-p:RestoreAdditionalProjectSources=$w/feed" "-p:NetDot2DNativeVersion=$native" -p:NetDot2DAudio=true -p:NetDot2DText=true \
        "-p:NetDot2DPack=$w/pack" "-p:NetDot2DProbeSources=$p" -p:NetDot2DIncludeSamples=false
)
test -f "$w/publish/libnetdot2d.so"
if [[ -f "$bridge/libSDL3.so.0" ]]; then
    test -f "$w/publish/libSDL3.so.0"
else
    test ! -e "$w/publish/libSDL3.so.0"
fi
test ! -e "$w/publish/licenses/netdot2d-native/SDL3.txt"
timeout 15 dotnet "$w/publish/Consumer.dll" "$w/game.ndpack" | tee "$w/package.log"
grep -Fxq 'PACKAGE VIDEO FINISHED' "$w/package.log"
cp "$w/game.ndpack" "$w/publish/pack.ndpack"
mkdir "$w/publish/pack"
printf 'broken directory pack' >"$w/publish/pack/scene.ndb"
timeout 15 dotnet "$w/publish/Consumer.dll" | tee "$w/default-package.log"
grep -Fxq 'PACKAGE VIDEO FINISHED' "$w/default-package.log"
printf 'broken archive pack' >"$w/publish/pack.ndpack"
cp -a "$w/pack/." "$w/publish/pack/"
if timeout 15 dotnet "$w/publish/Consumer.dll" 2>"$w/default-bad.log"; then
    echo 'Invalid sibling archive was silently ignored' >&2
    exit 1
fi
grep -Fq 'unsupported NetDot2D resource archive' "$w/default-bad.log"
rm "$w/publish/pack.ndpack"
timeout 15 dotnet "$w/publish/Consumer.dll" | tee "$w/default-directory.log"
grep -Fxq 'PACKAGE VIDEO FINISHED' "$w/default-directory.log"
timeout 15 dotnet "$w/contributor/bin/NetDot2D.Runtime/debug/NetDot2D.Runtime.dll" "$w/game.ndpack" | tee "$w/source.log"
grep -Fxq 'PACKAGE VIDEO FINISHED' "$w/source.log"
python3 - "$w" <<'PY'
from array import array
from pathlib import Path
import sys

w = Path(sys.argv[1])
assert len(set((w / 'frame.ppm').read_bytes()[-96*64*3:])) > 16
assert max(array('f', (w / 'mix.f32').read_bytes())) > .05
PY
mv "$w/publish/libnetdot2d.so" "$w/libnetdot2d.so"
if dotnet "$w/publish/Consumer.dll" capture "$w/game.ndpack" "$w/missing.ppm" 2>"$w/missing.log"; then
    echo 'Package unexpectedly launched without the native bridge' >&2
    exit 1
fi
grep -q 'Cannot load the NetDot2D.Native ABI' "$w/missing.log"
echo 'PASS two NuGet packages: package-only consumer and managed source build with the same prebuilt bridge'
