#!/usr/bin/env python3
"""Compile selected Godot 4.8 vendor sources to private, PIC archives."""
import concurrent.futures
import fcntl
import hashlib
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile


godot, cache, png = (Path(value).resolve() for value in sys.argv[1:4])
features = set(sys.argv[4:])
vendor = godot / "thirdparty"
ft, hb, br, jpg, webp = (vendor / n for n in ("freetype", "harfbuzz", "brotli", "libjpeg-turbo/src", "libwebp"))
cc, cxx, ar = [os.environ.get(k, default) for k, default in (("CC", "cc"), ("CXX", "c++"), ("AR", "ar"))]
z = vendor / "zlib"
common = ["-O2", "-flto", "-fPIC", "-ffunction-sections", "-fdata-sections", "-fvisibility=hidden"]
jobs = {}


def paths(module, variable="thirdparty_sources"):
    script = (godot / "modules" / module / "SCsub").read_text()
    return re.findall(r'^\s*"([^"]+\.(?:c|cc|cpp))",', script.split(variable+" = [",1)[1].split("]",1)[0], re.M)


def archive(name, compiler, options, directory, files, variant=""):
    merged = common + options
    jobs.setdefault(name, []).extend((compiler, merged, directory / f, variant) for f in files)


if "svg-only" not in features:
    archive("zlib", cc, [f"-I{z}"], z, sorted(p.name for p in z.glob("*.c")))
if "text" in features:
    archive("freetype", cc, [f"-I{ft}/include",f"-I{png}",f"-I{br}/include",f"-I{hb}/src",f"-I{z}",
        "-DFT2_BUILD_LIBRARY","-DFT_CONFIG_OPTION_USE_PNG","-DFT_CONFIG_OPTION_SYSTEM_ZLIB",
        "-DFT_CONFIG_OPTION_USE_BROTLI","-DFT_CONFIG_OPTION_USE_HARFBUZZ"],
        ft, paths("freetype") + ["src/sfnt/sfnt.c"])
    # Keep shaping, hb-ft and text layout; PDF/vector rendering, ICU and subsetting are not used by this bridge.
    sources = [f for f in paths("text_server_adv") if not Path(f).name.startswith(
        ("hb-icu.cc","hb-subset.cc","hb-vector","hb-raster"))] + ["src/hb-ft.cc"]
    archive("harfbuzz", cxx, [f"-I{ft}/include",f"-I{png}",f"-I{hb}/src","-std=c++17","-fno-exceptions",
        "-fno-rtti","-DHAVE_FREETYPE=1","-DHAVE_PTHREAD=1","-DHAVE_PNG=1","-DHAVE_ZLIB=1"], hb, sources)
    archive("brotli", cc, [f"-I{br}/include"], br,
        sorted(str(p.relative_to(br)) for sub in ("dec","common") for p in (br/sub).glob("*.c")))
if "jpeg" in features:
    archive("jpeg", cc, [f"-I{jpg}"], jpg, paths("jpg","thirdparty_sources_common"), "common-")
    for depth in (8,12):
        archive("jpeg",cc,[f"-I{jpg}",f"-DBITS_IN_JSAMPLE={depth}"],jpg,
                paths("jpg","thirdparty_sources_bit_dependent"),f"{depth}-")
if "webp" in features:
    archive("webp",cc,[f"-I{webp}",f"-I{webp}/src"],webp,paths("webp"))

if features & {"svg", "svg-only"}:
    tvg = vendor / "thorvg"
    config = Path(__file__).resolve().parents[2] / "src" / "native" / "svg"
    includes = ["inc", "src/common", "src/loaders/svg", "src/loaders/raw", "src/renderer", "src/renderer/cpu_engine"]
    sources = [source for source in paths("svg") if not source.startswith("src/loaders/external_")]
    archive("thorvg", cxx, ["-std=c++17", "-DTVG_STATIC", f"-I{config}",
        *(f"-I{tvg / directory}" for directory in includes)], tvg, sources)

# Cache each archive by content, compiler and flags, so C#-only builds reuse the native dependencies.
roots = {"zlib":[z], "freetype": [ft, hb/"src", png, br/"include", z], "harfbuzz": [hb, ft/"include", png, z],
         "brotli": [br], "jpeg": [jpg], "webp": [webp]}
if "thorvg" in jobs:
    roots["thorvg"] = [tvg, config]
cache.mkdir(parents=True,exist_ok=True)
outputs=[]
for name, commands in jobs.items():
    digest=hashlib.sha256(Path(__file__).read_bytes())
    digest.update(repr(commands).encode())
    digest.update(subprocess.check_output([commands[0][0],"--version"]))
    for tree in roots[name]:
        for f in sorted(tree.rglob("*")):
            if f.is_file() and f.suffix in (".h", ".hh", ".c", ".cc", ".cpp", ".inl"):
                digest.update(str(f.relative_to(tree)).encode())
                digest.update(f.read_bytes())
    key=digest.hexdigest()[:20]
    output=cache/f"lib{name}-{key}.a"
    with (cache/f".{name}-{key}.lock").open("a") as lock:
        fcntl.flock(lock,fcntl.LOCK_EX)
        if not output.is_file():
            print(f"Compiling native {name}",file=sys.stderr)
            with tempfile.TemporaryDirectory(dir=cache) as tmp:
                build=Path(tmp)
                def compile_one(command):
                    compiler,flags,source,variant=command
                    obj=build/(variant+source.stem+".o")
                    subprocess.run([compiler,*flags,"-c",str(source),"-o",str(obj)],check=True)
                    return str(obj)
                with concurrent.futures.ThreadPoolExecutor(max_workers=int(os.getenv("NETDOT2D_NATIVE_JOBS","6"))) as pool:
                    objects=list(pool.map(compile_one,commands))
                library=build/"out.a"
                subprocess.run([ar,"rcs",str(library),*objects],check=True)
                library.replace(output)
    outputs.append(str(output))
print("\n".join(outputs))
