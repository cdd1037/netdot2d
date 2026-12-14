#!/usr/bin/env bash
# Exercise a matching bridge; optionally assert a known-stale bridge fails at build time.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
source "$here/../../lib/runtime.sh"
w=$(mktemp -d)
trap 'rm -rf "$w"' EXIT
cp "$check_root/samples/assets/NetDot2D-CJK-Test.ttf" "$w/Custom.ttf"
cat >"$w/Game.csproj" <<EOF_MSBUILD
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType></PropertyGroup>
  <Import Project="$check_root/src/NetDot2D.Game.props" />
</Project>
EOF_MSBUILD
cat >"$w/project.godot" <<'GODOT'
config_version=5
[application]
run/main_scene="res://Main.tscn"
[display]
window/size/viewport_width=64
window/size/viewport_height=64
GODOT
cat >"$w/Main.tscn" <<'SCENE'
[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="1"]
[ext_resource type="FontFile" path="res://Custom.ttf" id="2"]
[node name="Main" type="Node2D"]
script=ExtResource("1")
[node name="Label" type="Label" parent="."]
theme_override_fonts/font=ExtResource("2")
SCENE
cat >"$w/Probe.cs" <<'CS'
using Godot;

public partial class Probe : Node2D
{
    public override void _Ready()
    {
        var builtin=new Label().GetThemeDefaultFont();
        Check(builtin.HasChar('A')&&!builtin.HasChar('界')&&!builtin.HasChar(0x1f600),
            "bundled WOFF2 has Latin, not CJK or emoji");
        Check(!builtin.HasChar(0xd800)&&!builtin.HasChar(-1)&&!builtin.HasChar(0x110000),
            "invalid Unicode values must never match");

        var custom=GetNode<Label>("Label").GetThemeFont("font");
        Check(custom.HasChar('界')&&!custom.HasChar('A')&&!custom.HasChar(0x10ffff),
            "TTF coverage must not include implicit system fallback or .notdef");
        var explicitChain=new SystemFont { FontNames=[], Fallbacks=[custom,builtin] };
        Check(explicitChain.HasChar('界')&&explicitChain.HasChar('A')&&!explicitChain.HasChar(0x10ffff),
            "only explicitly listed faces contribute to chain coverage");
        System.Console.WriteLine("PASS bundled WOFF2, packed TTF and explicit chain character coverage");
    }

    private static void Check(bool condition,string what)
    { if(!condition)throw new System.InvalidOperationException(what); }
}
CS
if [[ -n "${NETDOT2D_TEST_STALE_BRIDGE_DIR:-}" ]]; then
    if dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false \
        -p:NetDot2DNativeDir="$NETDOT2D_TEST_STALE_BRIDGE_DIR" >"$w/stale.log" 2>&1; then
        echo 'Expected a build-time error for the stale native bridge' >&2
        exit 1
    fi
    grep -F 'is missing exports: s2_font_has_char' "$w/stale.log"
    grep -Fq 'Then set NetDot2DNativeDir' "$w/stale.log"
fi

check_build_bridge "$w/bridge" --profile full --embed-sdl ogv
check_runtime_path "$w/bridge"
dotnet build "$w/Game.csproj" -m:1 -p:UseSharedCompilation=false -p:NetDot2DNativeDir="$w/bridge"
out="$w/bin/Debug/net10.0"
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy \
    dotnet "$out/Game.dll" capture "$out/pack.ndpack" "$w/frame.ppm" | tee "$w/run.log"
grep -Fxq 'PASS bundled WOFF2, packed TTF and explicit chain character coverage' "$w/run.log"
