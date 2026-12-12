#!/usr/bin/env python3
"""Prove that the release packages select the correct native asset per RID."""

import argparse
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
        for assembly in ("NetDot2D.Native.dll", "NetDot2D.Runtime.dll", "NetDot2D.Compatibility.dll"):
            if not (output / assembly).is_file():
                raise RuntimeError(f"{assembly} did not publish for {rid}")
        if rid == "linux-x64":
            assert_full_bridge(output / bridge)
            subprocess.run(["dotnet", str(output / "Consumer.dll"), "--help"], cwd=root, env=env, check=True)
        print(f"PASS {rid} clean-feed publish layout")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("feed", type=Path)
    parser.add_argument("version")
    args = parser.parse_args()
    feed = args.feed.resolve()
    check_archives(feed, args.version)
    for rid, bridge in NAMES.items():
        check_consumer(feed, args.version, rid, bridge)


if __name__ == "__main__":
    main()
