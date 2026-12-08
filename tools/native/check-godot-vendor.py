#!/usr/bin/env python3
"""Maintainer-only: compare NetDot2D's CMake source lists to a Godot tree."""
import argparse
import difflib
from pathlib import Path
import re
import sys


def source_list(godot, module, variable="thirdparty_sources"):
    script = (godot / "modules" / module / "SCsub").read_text(encoding="utf-8")
    section = re.search(r"(?m)^\s*" + variable + r"\s*=\s*\[(.*?)\]", script, re.S)
    if not section:
        raise ValueError(f"Godot {module}/SCsub no longer defines {variable} as a literal list")
    return re.findall(r'^\s*"([^"]+\.(?:c|cc|cpp))",', section[1], re.M)


def glob_sources(root, pattern):
    return sorted(p.relative_to(root).as_posix() for p in root.glob(pattern))


def render(godot):
    vendor = godot / "thirdparty"
    brotli = vendor / "brotli"
    # Keep shaping and hb-ft, not ICU, PDF/vector/raster output or subsetting.
    excluded = ("hb-icu.cc", "hb-subset.cc", "hb-vector", "hb-raster")
    lists = {
        "ZLIB": ("zlib", glob_sources(vendor / "zlib", "*.c")),
        "FREETYPE": ("freetype", source_list(godot, "freetype") + ["src/sfnt/sfnt.c"]),
        "HARFBUZZ": ("harfbuzz", [p for p in source_list(godot, "text_server_adv")
                                 if not Path(p).name.startswith(excluded)] + ["src/hb-ft.cc"]),
        "BROTLI": ("brotli", sorted(glob_sources(brotli, "dec/*.c") + glob_sources(brotli, "common/*.c"))),
        "JPEG_COMMON": ("libjpeg-turbo/src", source_list(godot, "jpg", "thirdparty_sources_common")),
        "JPEG_DEPTH": ("libjpeg-turbo/src", source_list(godot, "jpg", "thirdparty_sources_bit_dependent")),
        "WEBP": ("libwebp", source_list(godot, "webp")),
        "THORVG": ("thorvg", [p for p in source_list(godot, "svg") if not p.startswith("src/loaders/external_")]),
    }
    result = ["# Pinned vendor sources for Godot 4.8 RC 2. This file is read directly by CMake.",
              "# To review a Godot upgrade, run check-godot-vendor.py; --update regenerates the lists.",
              "# Review build flags and licenses separately when changing the pinned Godot version.", ""]
    for name, (root, sources) in lists.items():
        if not sources or len(set(sources)) != len(sources):
            raise ValueError(f"{name}: empty list or duplicate source")
        for source in sources:
            if not (vendor / root / source).is_file():
                raise ValueError(f"{name}: missing {root}/{source}")
        result.extend([f"set(NETDOT2D_{name}_SOURCES", *(f"  {p}" for p in sources), ")", ""])
    return "\n".join(result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("godot_src", type=Path)
    parser.add_argument("--update", action="store_true", help="rewrite the manifest instead of checking it")
    args = parser.parse_args()
    manifest = Path(__file__).with_name("GodotVendorSources.cmake")
    try:
        generated = render(args.godot_src)
        if args.update:
            manifest.write_text(generated, encoding="utf-8", newline="\n")
            print(f"Updated {manifest.name}. Review the source diff, build flags and licenses.")
        else:
            expected = manifest.read_text(encoding="utf-8")
            if generated != expected:
                sys.stderr.writelines(difflib.unified_diff(
                    expected.splitlines(keepends=True), generated.splitlines(keepends=True),
                    fromfile=manifest.name, tofile=str(args.godot_src),
                ))
                return 1
            print("Godot vendor source lists match the CMake manifest.")
    except (OSError, ValueError) as error:
        print(error, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
