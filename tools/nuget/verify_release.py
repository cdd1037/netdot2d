#!/usr/bin/env python3
"""Prove that the release packages select the correct native asset per RID."""

import argparse
import json
import os
import subprocess
import tempfile
from pathlib import Path
from xml.etree import ElementTree
from zipfile import ZipFile

from release_native import NAMES, REQUIRED_NOTICES, assert_full_bridge


def check_archives(feed, version):
    with ZipFile(feed / f"NetDot2D.Native.{version}.nupkg") as native:
        files = set(native.namelist())
        expected = {f"runtimes/{rid}/native/{file}" for rid, file in NAMES.items()}
        if {name for name in files if name.startswith("runtimes/")} != expected:
            raise RuntimeError("Native NuGet has missing or unexpected runtime assets")
        if "THIRD-PARTY-NOTICES.txt" not in files or not {f"licenses/{name}" for name in REQUIRED_NOTICES} <= files:
            raise RuntimeError("Native NuGet is missing required notices")
    with ZipFile(feed / f"NetDot2D.{version}.nupkg") as engine:
        if any(name.startswith("runtimes/") for name in engine.namelist()):
            raise RuntimeError("Managed NuGet unexpectedly carries native files")
        spec = ElementTree.fromstring(engine.read("NetDot2D.nuspec"))
        native_deps = [
            node.get("version") for node in spec.iter()
            if node.tag.rsplit("}", 1)[-1] == "dependency" and node.get("id") == "NetDot2D.Native"
        ]
        if native_deps != [f"[{version}]"]:
            raise RuntimeError(f"Unexpected native package dependency range: {native_deps}")


def check_consumer(feed, version, rid, bridge):
    with tempfile.TemporaryDirectory(prefix="netdot2d-release-") as tmp:
        root = Path(tmp)
        project = root / "project"
        project.mkdir()
        config = ElementTree.Element("configuration")
        sources = ElementTree.SubElement(config, "packageSources")
        ElementTree.SubElement(sources, "clear")
        ElementTree.SubElement(sources, "add", key="release", value=str(feed))
        ElementTree.ElementTree(config).write(root / "NuGet.Config")
        (project / "Consumer.csproj").write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
    <NetDot2DAutoEntryPoint>false</NetDot2DAutoEntryPoint>
    <UseAppHost>false</UseAppHost><NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="NetDot2D" Version="[{version}]" /></ItemGroup>
</Project>
""", encoding="utf-8")
        (project / "Program.cs").write_text("return NetDot2D.Runtime.Player.Run(args);\n", encoding="utf-8")
        env = dict(os.environ, NUGET_PACKAGES=str(root / "packages"))
        output = root / "publish"
        subprocess.run(["dotnet", "publish", "-r", rid, "--self-contained", "false", "-o", str(output)],
                       cwd=project, env=env, check=True)

        found = {path.name for path in output.iterdir() if path.name in NAMES.values()}
        if found != {bridge} or any("sdl3" in path.name.lower() for path in output.iterdir()):
            raise RuntimeError(f"Unexpected publish layout for {rid}: {sorted(found)}")
        for assembly in ("NetDot2D.Native.dll", "NetDot2D.Runtime.dll", "NetDot2D.Contract.dll", "NetDot2D.Compatibility.dll"):
            if not (output / assembly).is_file():
                raise RuntimeError(f"{assembly} did not publish for {rid}")
        if rid == "linux-x64":
            assert_full_bridge(output / bridge)
            subprocess.run(["dotnet", str(output / "Consumer.dll"), "--help"], cwd=root, env=env, check=True)
        print(f"PASS {rid} clean-feed publish layout")


def check_game_host(feed, version, source):
    """Run real games with default integration, not just an app calling --help."""
    repo = Path(__file__).resolve().parents[2]
    with tempfile.TemporaryDirectory(prefix="netdot2d-game-") as tmp:
        cache = Path(tmp) / "packages"
        root = Path(tmp) / "project"
        root.mkdir()
        environment = dict(os.environ, NUGET_PACKAGES=str(cache),
                           SDL_VIDEODRIVER="offscreen", SDL_AUDIODRIVER="dummy")
        project = root / "Game.csproj"
        # Source builds need the public compiler dependencies, but they must take
        # the new local Native package from the feed, before it is published.
        restore = f"-p:RestoreAdditionalProjectSources={feed}" if source else f"-p:RestoreSources={feed}"
        integration = (f'<Import Project="{repo.as_posix()}/src/NetDot2D.Game.props" />' if source
                       else f'<ItemGroup><PackageReference Include="NetDot2D" Version="[{version}]" /></ItemGroup>')
        project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><NuGetAudit>false</NuGetAudit></PropertyGroup>
  {integration}
</Project>
""", encoding="utf-8")
        (root / "project.godot").write_text("""config_version=5
[application]
config/name="ABI 2 Game"
run/main_scene="res://Entry.tscn"
[display]
window/size/viewport_width=96
window/size/viewport_height=64
""", encoding="utf-8")
        (root / "Entry.tscn").write_text("""[gd_scene format=3]
[ext_resource type="Script" path="res://Probe.cs" id="1"]
[node name="Entry" type="Node2D"]
script = ExtResource("1")
""", encoding="utf-8")
        (root / "Probe.cs").write_text("""using Godot;
public partial class Probe : Node2D
{
    public override void _Ready()
    {
        if (GetWindow()?.Title != "ABI 2 Game")
            throw new System.InvalidOperationException("Project title was not applied.");
        System.Console.WriteLine("RELEASE GAME READY");
        GetTree()!.Quit();
    }
}
""", encoding="utf-8")
        result = subprocess.run(
            ["dotnet", "run", "--project", str(project), restore, "-p:UseSharedCompilation=false"],
            cwd=root, env=environment, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
            text=True, timeout=240)
        print(result.stdout, end="")
        if result.returncode or "RELEASE GAME READY" not in result.stdout.splitlines():
            raise RuntimeError("Default game startup failed")
        # A normal restore records what was used even if an unrelated cached
        # package with the same ID exists outside the fixture.
        libraries = json.loads((root / "obj/project.assets.json").read_text(encoding="utf-8"))["libraries"]
        native = [name for name in libraries if name.lower().startswith("netdot2d.native/")]
        if not source and native != [f"NetDot2D.Native/{version}"]:
            raise RuntimeError(f"Unexpected restored native package: {native}")
        output = root / "bin/Debug/net10.0"
        native_paths = list(output.rglob("libnetdot2d.so"))
        if len(native_paths) != 1:
            raise RuntimeError(f"Expected one Linux native bridge in the game output: {native_paths}")
        assert_full_bridge(native_paths[0])
        print(f"PASS default {'source' if source else 'package'} game uses release ABI")



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    parser.add_argument("--live-games", action="store_true",
                        help="run default source and package game integrations (Linux with Vulkan)")
    args = parser.parse_args()
    feed = args.feed.resolve()
    check_archives(feed, args.version)
    for rid, bridge in NAMES.items():
        check_consumer(feed, args.version, rid, bridge)
    if args.live_games:
        check_game_host(feed, args.version, source=False)
        check_game_host(feed, args.version, source=True)


if __name__ == "__main__":
    main()
