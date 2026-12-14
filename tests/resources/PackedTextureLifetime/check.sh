#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../../.." && pwd)
source "$root/tests/lib/runtime.sh"
w=$(mktemp -d)
echo "Packed texture lifetime evidence: $w"
mkdir -p "$w/pack" "$w/probe"
cp "$here/Probe.cs.in" "$w/probe/PackedTextureProbe.cs"
cat >"$w/pack/Bindings.g.cs" <<'CS'
namespace NetDot2D.Runtime;
internal static class Bindings
{
    public static Godot.Node Create(NetDot2D.Pack.NodeRecord record, Assets assets)
        => throw new System.InvalidOperationException("test scene has no bound script");
}
CS
dotnet build "$root/tools/NetDot2D.Cli" --artifacts-path "$w/tool" -m:1 -p:UseSharedCompilation=false
cli="$w/tool/bin/NetDot2D.Cli/debug/NetDot2D.Cli.dll"
printf '%s\n' '{"Version":10,"Width":32,"Height":16,"Nodes":[{"Parent":-1,"Name":"TileScaffold","Kind":"TileMapLayer","Fields":{},"Tiles":{"Width":8,"Height":8,"Enabled":true,"Visible":true,"Definitions":[{"Texture":"unused","Source":0,"AtlasX":0,"AtlasY":0,"Alternate":0,"U":0,"V":0,"FlipX":false,"FlipY":false}],"Cells":[0,0,0]}}]}' >"$w/scaffold.json"
dotnet "$cli" dev pack encode "$w/scaffold.json" "$w/pack/scene.ndb"
dotnet "$cli" dev shaders "$w/pack"
check_build_bridge "$w/bridge" --profile core
cat >"$w/probe.targets" <<'XML'
<Project>
  <PropertyGroup Condition="'$(MSBuildProjectName)' == 'NetDot2D.Runtime'">
    <StartupObject>NetDot2D.Runtime.PackedTextureProbe</StartupObject>
  </PropertyGroup>
</Project>
XML
check_jit "$w" -p:NetDot2DIncludeSamples=false -p:NetDot2DProbeSources="$w/probe" \
    -p:CustomBeforeMicrosoftCommonTargets="$w/probe.targets"
check_runtime_path "$w/bridge"
SDL_VIDEODRIVER=offscreen timeout 20 dotnet "$(check_jit_dll "$w")" "$w/pack" "$w"
python3 - "$w/a.ppm" <<'PY'
from pathlib import Path
import sys
rgb = Path(sys.argv[1]).read_bytes().split(b'\n',3)[-1]
assert len(rgb) == 32*16*3
def pixel(x,y):
    start = (y*32+x)*3
    return list(rgb[start:start+3])
t = pixel(4,4)
s = pixel(20,4)
assert t[1] > t[0]*2 and s[0] > s[1]*2, (t,s)
PY
