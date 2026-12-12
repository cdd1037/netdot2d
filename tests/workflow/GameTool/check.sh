#!/usr/bin/env bash
set -euo pipefail
verify_aot=false
if [[ $# == 1 && "$1" == --verify-aot ]]; then
    verify_aot=true
elif [[ $# != 0 ]]; then
    echo 'Usage: check probe GameTool [--verify-aot]' >&2
    exit 2
fi
root="$(cd "$(dirname "$0")/../../.." && pwd)"
source "$root/tests/lib/runtime.sh"
w="$(mktemp -d)"
trap 'rm -rf "$w"' EXIT
game="$w/External Game"
mkdir -p "$game/code" "$game/scenes" "$w/Shared" "$w/Adapter/Properties/PublishProfiles" "$w/Package" "$w/game-feed"
export XDG_DATA_HOME="$w/data"
export SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy

cat >"$game/project.godot" <<'GODOT'
config_version=5
[application]
config/name="Tool consumer"
run/main_scene="res://scenes/Entry.tscn"
GODOT
cat >"$game/netdot2d.json" <<'JSON'
{
  "scenes": ["res://scenes/SideRoom.tscn"]
}
JSON
cat >"$game/scenes/Entry.tscn" <<'SCENE'
[gd_scene load_steps=2 format=3]

[ext_resource type="Script" path="res://code/Entry.cs" id="1"]

[node name="Entry" type="Node2D"]
script = ExtResource("1")
SCENE
printf '[gd_scene format=3]\n[node name="SideRoom" type="Node2D"]\n' >"$game/scenes/SideRoom.tscn"
printf '<Project><Target Name="MustNotRun" BeforeTargets="Build"><Error Text="Do not run the Godot project" /></Target></Project>\n' >"$game/OriginalGodot.csproj"
cat >"$game/code/Entry.cs" <<'CS'
using Godot;
using Shared;

public partial class Entry : Node2D
{
    [Signal] public delegate void ReadyToReportEventHandler();

    public override void _Ready()
    {
        ReadyToReport += () => GD.Print($"{Message.Value} {string.Join(" ", OS.GetCmdlineUserArgs())}");
        if (GD.Load<PackedScene>("res://scenes/SideRoom.tscn") is null)
            throw new InvalidOperationException("Extra scene was not exported.");
        EmitSignal(SignalName.ReadyToReport);
        GetTree()!.Quit();
    }
}
CS
printf 'namespace Shared; public static class Message { public static string Value => LocalPackage.Marker.Value; }\n' >"$w/Shared/Message.cs"
cat >"$w/Package/Marker.csproj" <<'MSBUILD'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <PackageId>NetDot2D.GameToolFixture</PackageId>
  </PropertyGroup>
</Project>
MSBUILD
printf 'namespace LocalPackage; public static class Marker { public static string Value => "EXTERNAL_GAME_READY"; }\n' >"$w/Package/Marker.cs"
version=0.0.0-gametool.$(date +%s).$RANDOM
dotnet pack "$w/Package" -m:1 -p:UseSharedCompilation=false -p:PackageVersion="$version" -o "$w/game-feed"
cat >"$w/NuGet.Config" <<CFG
<configuration>
  <packageSources>
    <clear />
    <add key="game" value="$w/game-feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
CFG
cat >"$w/Shared/Shared.csproj" <<MSBUILD
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D.GameToolFixture" Version="$version" /></ItemGroup>
</Project>
MSBUILD
bridge="${NETDOT2D_TEST_BRIDGE_DIR:-$w/bridge}"
if [[ -z "${NETDOT2D_TEST_BRIDGE_DIR:-}" ]]; then
    check_build_bridge "$bridge" --profile full --embed-sdl ogv
fi
bash "$root/tools/nuget/pack.sh" native "$bridge" "$w/game-feed" "$version"
bash "$root/tools/nuget/pack.sh" managed "$w/game-feed" "$version" "$version"

cat >"$w/Adapter/Game.csproj" <<MSBUILD
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>ExampleGame</AssemblyName>
    <PublishSelfContained>true</PublishSelfContained>
    <NetDot2DProjectDir>../External Game</NetDot2DProjectDir>
  </PropertyGroup>
  <PropertyGroup Condition="'\$(Configuration)' == 'Release'">
    <PublishTrimmed>true</PublishTrimmed>
    <TrimMode>full</TrimMode>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NetDot2D" Version="$version" />
    <Compile Include="../External Game/code/**/*.cs" />
    <ProjectReference Include="../Shared/Shared.csproj" />
    <TrimmerRootAssembly Include="Marker" />
  </ItemGroup>
  <Target Name="GamePublishProof" AfterTargets="Publish">
    <WriteLinesToFile File="\$(PublishDir)/game-publish.txt" Lines="\$(MSBuildProjectName):\$(AssemblyName):\$(PublishProfile):\$(PublishTrimmed):\$(PublishAot)" Overwrite="true" />
  </Target>
</Project>
MSBUILD

cat >"$w/Adapter/Properties/PublishProfiles/Untrimmed.pubxml" <<'MSBUILD'
<Project>
  <PropertyGroup><PublishTrimmed>false</PublishTrimmed></PropertyGroup>
</Project>
MSBUILD

dotnet pack "$root/tools/NetDot2D.Cli" -m:1 -p:UseSharedCompilation=false -p:PackageVersion="$version" \
    --artifacts-path "$w/artifacts" -o "$w/game-feed"
cd "$game"
dotnet new tool-manifest
dotnet tool install NetDot2D.Cli --source "$w/game-feed" --version "$version"
(cd code && dotnet tool run netdot2d init --version "$version")
test -f "$game/netdot2d/Game.csproj"
grep -Fq "Version=\"$version\"" "$game/netdot2d/Game.csproj"
if dotnet tool run netdot2d init --version "$version"; then exit 1; fi

host="$w/Adapter/Game.csproj"
timeout 180 dotnet run --project "$host" -p:UseSharedCompilation=false -- "daily run" | tee "$w/run.log"
grep -Fxq 'EXTERNAL_GAME_READY daily run' "$w/run.log"

dotnet build "$host" --no-restore -m:1 -p:UseSharedCompilation=false -o "$w/dev"
test -s "$w/dev/Shared.dll"
test -s "$w/dev/Marker.dll"
test ! -e "$w/dev/NetDot2D.Cli.dll"
timeout 30 "$w/dev/ExampleGame" dev-build | grep -Fx 'EXTERNAL_GAME_READY dev-build'

# The user's AssemblyName, trimmer item and custom publish target must all take effect.
direct=(dotnet publish "$host" -m:1 -p:UseSharedCompilation=false)
out="$w/player"
"${direct[@]}" -o "$out"
test -s "$out/libcoreclr.so"
test -s "$out/Marker.dll"
grep -Eq '^Game:ExampleGame::true:(false)?$' "$out/game-publish.txt"
timeout 30 "$out/ExampleGame" player | grep -Fx 'EXTERNAL_GAME_READY player'

"${direct[@]}" -p:PublishProfile=Untrimmed -o "$w/untrimmed"
test -s "$w/untrimmed/Shared.dll"
test -s "$w/untrimmed/Marker.dll"
grep -Eq '^Game:ExampleGame:Untrimmed:false:(false)?$' "$w/untrimmed/game-publish.txt"
timeout 30 "$w/untrimmed/ExampleGame" untrimmed | grep -Fx 'EXTERNAL_GAME_READY untrimmed'
test "$(stat -c %s "$out/System.Private.CoreLib.dll")" -lt "$(stat -c %s "$w/untrimmed/System.Private.CoreLib.dll")"
engine="${NUGET_PACKAGES:-$HOME/.nuget/packages}/netdot2d/$version"
test -s "$engine/tools/net10.0/NetDot2D.Cli.dll"
test ! -e "$out/NetDot2D.Cli.dll"
test ! -d "$engine/tools/net10.0/engine"
echo 'PASS standard game project: packaged exporter, signal generator, custom publish targets, trimming and profile'

if "$verify_aot"; then
    cat >"$w/Adapter/Properties/PublishProfiles/Native.pubxml" <<'MSBUILD'
<Project>
  <PropertyGroup><PublishAot>true</PublishAot></PropertyGroup>
</Project>
MSBUILD
    "${direct[@]}" -p:PublishProfile=Native -o "$w/native"
    test ! -e "$w/native/libcoreclr.so"
    test ! -e "$w/native/ExampleGame.dll"
    grep -Fxq 'Game:ExampleGame:Native:true:true' "$w/native/game-publish.txt"
    timeout 30 "$w/native/ExampleGame" native | grep -Fx 'EXTERNAL_GAME_READY native'
    echo 'PASS Native AOT from the game project'
fi
