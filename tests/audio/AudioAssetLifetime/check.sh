#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
mkdir -p "$w/pack" "$w/probe"
cp "$here/Probe.cs.in" "$w/probe/AudioAssetLifetimeProbe.cs"
cat >"$w/pack/Bindings.g.cs" <<'CS'
namespace NetDot2D.Runtime;
internal static class Bindings
{
    public static Godot.Node Create(NetDot2D.Pack.NodeRecord record,Assets assets)
        => throw new System.InvalidOperationException("test does not load a scene");
}
CS
cat >"$w/probe.targets" <<'XML'
<Project>
  <PropertyGroup Condition="'$(MSBuildProjectName)' == 'NetDot2D.Runtime'">
    <StartupObject>NetDot2D.Runtime.AudioAssetLifetimeProbe</StartupObject>
  </PropertyGroup>
</Project>
XML
check_build_bridge "$w/bridge" audio
check_jit "$w" -p:NetDot2DAudio=true -p:NetDot2DIncludeSamples=false -p:NetDot2DProbeSources="$w/probe" \
    -p:CustomBeforeMicrosoftCommonTargets="$w/probe.targets"
check_runtime_path "$w/bridge"
SDL_AUDIODRIVER=dummy timeout 20 dotnet "$(check_jit_dll "$w")" "$w/pack"
