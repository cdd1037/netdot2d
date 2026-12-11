#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
if [[ $# != 2 || $(uname -sm) != "Linux x86_64" ]]; then
    echo "Usage: $0 LOCAL_NUGET_FEED NATIVE_VERSION (Linux x64, .NET 10, Vulkan, FFmpeg)" >&2
    exit 2
fi
feed=$(cd "$1" && pwd)
native=$2
engine=0.2.0-singlelab.1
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
    <PublishSingleFile>true</PublishSingleFile><IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
    <DebugType>none</DebugType><NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D" Version="[$engine]" /></ItemGroup>
</Project>
XML
dotnet restore consumer "${sources[@]}"
dotnet publish consumer -c Release --no-restore -m:1 -p:UseSharedCompilation=false -o "$w/loose"
# Preserve notice files from the published bridge even when the Native package
# supplies them as separate content (as the first public preview did).
native_notices="${NUGET_PACKAGES:-"$HOME/.nuget/packages"}/netdot2d.native/$native/licenses"
mkdir -p pack/licenses/netdot2d-native pack/licenses/fonts
cp "$native_notices/"*.txt pack/licenses/netdot2d-native/
if [[ -d loose/licenses/netdot2d-native ]]; then
    cp loose/licenses/netdot2d-native/*.txt pack/licenses/netdot2d-native/
fi
cp "$root/licenses/fonts/OpenSans-OFL.txt" pack/licenses/fonts/
# Only the executable and an explicitly handled notices directory are expected.
test "$(find loose -type f ! -path 'loose/licenses/*' -printf '%P\n')" = Game
cli_run dev pack bundle "$w/pack" "$w/game.ndpack"
cli_run dev pack embed "$w/loose/Game" "$w/game.ndpack" "$w/dist/Game"
test "$(find dist -type f -printf '%P\n')" = Game

run() {
    env -u DOTNET_BUNDLE_EXTRACT_BASE_DIR HOME="$w/isolated-home" SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy timeout 20 "$@"
}
run "$w/dist/Game" >run.log
grep -Fxq 'SINGLE OGV FINISHED' run.log
run "$w/loose/Game" capture "$w/game.ndpack" "$w/external.ppm" --audio "$w/external.f32"
run "$w/dist/Game" capture "$w/dist/Game" "$w/embedded.ppm" --audio "$w/embedded.f32"
cmp external.ppm embedded.ppm
cmp external.f32 embedded.f32
test -s embedded.f32
so=$(find isolated-home/.net -name libnetdot2d.so -print -quit)
test -n "$so"
cmp "$so" "$bridge"
test -z "$(find isolated-home/.net -type f \( -name '*.ndpack' -o -name '*.ogv' -o -name 'scene.ndb' -o -name '*.woff2' \) -print -quit)"
test "$(find dist -type f -printf '%P\n')" = Game
# An explicit pack argument still wins even for an embedded executable.
printf 'not a pack' >bad.ndpack
if run "$w/dist/Game" "$w/bad.ndpack" >bad.log 2>&1; then
    echo 'The executable ignored a malformed explicit override.' >&2; exit 1
fi
grep -q 'unsupported NetDot2D resource archive' bad.log
python3 - <<'PY'
from array import array
from pathlib import Path
assert len(set(Path('embedded.ppm').read_bytes()[-96*64*3:])) > 16
with open('embedded.f32','rb') as f:
    a=array('f')
    a.frombytes(f.read())
assert max(a)>0.05
for p in ('loose/Game','game.ndpack','dist/Game'):
    print(f'{p}: {Path(p).stat().st_size} bytes')
PY
find isolated-home/.net -type f -printf 'Extracted: %f (%s bytes)\n' | sort
echo 'PASS one executable: bundled native bridge; direct embedded PNG, font and OGV access'
