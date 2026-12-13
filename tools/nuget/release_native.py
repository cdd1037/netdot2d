#!/usr/bin/env python3
"""Prepare and verify the native artifacts handled by the release workflow."""

import argparse
import ctypes
import os
import shutil
import subprocess
from pathlib import Path

NAMES = {
    "linux-x64": "libnetdot2d.so",
    "win-x64": "netdot2d.dll",
    "osx-arm64": "libnetdot2d.dylib",
}
REQUIRED_NOTICES = {
    "SDL3.txt", "zlib.txt", "libpng.txt", "brotli.txt", "harfbuzz.txt",
    "freetype.txt", "libjpeg-turbo.txt", "libjpeg-ijg.txt", "libwebp.txt",
    "libwebp-PATENTS.txt", "thorvg.txt", "dr_mp3-LICENSE.txt",
    "libogg.txt", "libvorbis.txt", "libtheora.txt",
}
EXPORTS = (
    "s2_open_root", "s2_open_child", "s2_open_alpha_child", "s2_child_relationship", "s2_pump_live", "s2_poll_queued", "s2_open_file_dialog", "s2_png_open",
    "s2_audio_open", "s2_vorbis_open", "s2_font_open_file",
    "s2_mp3_open", "s2_jpeg_decode", "s2_webp_decode", "s2_svg_decode",
    "s2_ogv_open_v2", "s2_font_open_reader", "s2_ogv_open_reader",
    "s2_font_with_system_fallback", "s2_font_has_char",
)


def assert_full_bridge(path):
    library = ctypes.CDLL(str(path.resolve()))
    for export in EXPORTS:
        getattr(library, export)
    library.s2_abi_version.restype = ctypes.c_uint
    library.s2_capabilities.restype = ctypes.c_uint
    required = 1 | 2 | 4 | 16  # Audio, text, OGV, live window pump.
    if library.s2_abi_version() != 2 or library.s2_capabilities() & required != required:
        raise RuntimeError(f"Unexpected native ABI or capabilities for {path}")


def check_embedded(rid, path):
    if rid.startswith("linux-"):
        command = ["readelf", "-d", str(path)]
    elif rid.startswith("osx-"):
        command = ["otool", "-L", str(path)]
    else:
        objdump = shutil.which("llvm-objdump")
        if not objdump:
            objdump = Path(os.environ["ProgramFiles"]) / "LLVM" / "bin" / "llvm-objdump.exe"
        command = [str(objdump), "-p", str(path)]
    imports = subprocess.check_output(command, text=True)
    if any("sdl3.dll" in line.lower() or "libsdl3" in line.lower() for line in imports.splitlines()
           if "NEEDED" in line or rid.startswith("osx-") or "DLL Name:" in line):
        raise RuntimeError(f"{path} depends on a separate SDL library")


def copy_notices(source, dest):
    names = {path.name for path in source.glob("*.txt")}
    missing = REQUIRED_NOTICES - names
    if missing:
        raise RuntimeError(f"Missing license notices in {source}: {sorted(missing)}")
    dest.mkdir(parents=True, exist_ok=True)
    for name in sorted(names):
        before, after = source / name, dest / name
        # Windows checkout may materialize tracked notices with CRLF.
        # Canonicalize line endings only; differing notice text still fails.
        notice = before.read_bytes().replace(b"\r\n", b"\n")
        if after.exists() and notice != after.read_bytes():
            raise RuntimeError(f"Conflicting license notices: {name}")
        after.write_bytes(notice)


def stage(rid, source, dest):
    path = source / NAMES[rid]
    check_embedded(rid, path)
    assert_full_bridge(path)
    target = dest / "runtimes" / rid / "native" / path.name
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(path, target)
    copy_notices(source / "licenses", dest / "licenses")


def assemble(source, dest):
    for rid, name in NAMES.items():
        artifact = source / f"bridge-{rid}"
        relative = Path("runtimes") / rid / "native" / name
        source_file = artifact / relative
        target = dest / relative
        if {path.name for path in source_file.parent.iterdir()} != {name}:
            raise RuntimeError(f"Unexpected extra native libraries for {rid}")
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source_file, target)
        copy_notices(artifact / "licenses", dest / "licenses")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    stage_args = commands.add_parser("stage", help="Verify and stage the bridge of the current host")
    stage_args.add_argument("rid", choices=NAMES)
    assemble_args = commands.add_parser("assemble", help="Combine the required desktop bridge artifacts")
    for command in (stage_args, assemble_args):
        command.add_argument("source", type=Path)
        command.add_argument("dest", type=Path)
    args = parser.parse_args()
    if args.command == "stage":
        stage(args.rid, args.source, args.dest)
    else:
        assemble(args.source, args.dest)


if __name__ == "__main__":
    main()
