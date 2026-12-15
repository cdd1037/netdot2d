"""Build or repackage one pinned host tool. Run from the repository root."""
import hashlib
import io
import json
from pathlib import Path
import subprocess
import sys
import tarfile
import urllib.request
import zipfile

CROSS = "d8e3e2b141b8c8a167b2e3984736a6baacff316c"  # vulkan-sdk-1.4.321.0
DXC = "1.8.2505.1"
DOWNLOADS = {
    "win-x64": ("dxc_2025_07_14.zip", "9ad895a6b039e3a8f8c22a1009f866800b840a74b50db9218d13319e215ea8a4"),
    "linux-x64": ("linux_dxc_2025_07_14.x86_64.tar.gz", "f2213da1fc99dc8778c8823078e16ba97c7f80f86a1d4520ab1adf4b462bc48c"),
}


def run(*args):
    subprocess.run(args, check=True)


def build_cross(work, rid):
    src = work / "source"
    build = work / "build"
    run("git", "init", src)
    run("git", "-C", src, "fetch", "--depth=1", "https://github.com/KhronosGroup/SPIRV-Cross.git", CROSS)
    run("git", "-C", src, "checkout", "--detach", CROSS)
    run("cmake", "-S", src, "-B", build, "-DCMAKE_BUILD_TYPE=Release", "-DSPIRV_CROSS_ENABLE_TESTS=OFF")
    run("cmake", "--build", build, "--config", "Release", "--target", "spirv-cross", "--parallel", "3")
    name = "spirv-cross.exe" if rid == "win-x64" else "spirv-cross"
    binary, = build.rglob(name)
    return {name: binary.read_bytes(), "LICENSE": (src / "LICENSE").read_bytes()}


def get_dxc(rid):
    name, digest = DOWNLOADS[rid]
    url = f"https://github.com/microsoft/DirectXShaderCompiler/releases/download/v{DXC}/{name}"
    with urllib.request.urlopen(url, timeout=120) as response:
        data = response.read()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError(f"Unexpected SHA-256 for {name}")
    if rid == "win-x64":
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            files = {file: archive.read("bin/x64/" + file) for file in ("dxc.exe", "dxcompiler.dll", "dxil.dll")}
            files.update({f: archive.read(f) for f in archive.namelist() if f.lower().startswith("license")})
    else:
        with tarfile.open(fileobj=io.BytesIO(data)) as archive:
            files = {f.name.removeprefix("./"): archive.extractfile(f).read() for f in archive if f.isfile()
                     and (f.name.removeprefix("./") in ("bin/dxc", "lib/libdxcompiler.so", "lib/libdxil.so")
                          or f.name.removeprefix("./").lower().startswith("license"))}
    if not any(f.lower().startswith("license") for f in files):
        raise ValueError("Missing DXC licenses")
    return files


def main(tool, rid, output):
    tag = {"spirv-cross": "spirv-cross-1.4.321.0", "dxc": "dxc-" + DXC}[tool]
    work = Path("work") / tool
    work.mkdir(parents=True, exist_ok=True)
    files = build_cross(work, rid) if tool == "spirv-cross" else get_dxc(rid)
    for name, data in files.items():
        path = work / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        path.chmod(0o755)
    with zipfile.ZipFile("tools/NetDot2D.Cli/Shaders/Builtins.zip") as archive:
        (work / "in.spv").write_bytes(archive.read("default.vert.spv"))
    if tool == "spirv-cross":
        exe = work / ("spirv-cross.exe" if rid == "win-x64" else "spirv-cross")
        run(exe, work / "in.spv", "--msl", "--msl-decoration-binding", "--output", work / "out.msl")
        run(exe, work / "in.spv", "--hlsl", "--shader-model", "60", "--output", work / "out.hlsl")
    else:
        exe = work / ("dxc.exe" if rid == "win-x64" else "bin/dxc")
        (work / "test.hlsl").write_text("float4 main(float4 p : POSITION) : SV_Position { return p; }")
        run(exe, "-T", "vs_6_0", "-E", "main", "-Fo", work / "test.dxil", work / "test.hlsl")
        if not any((work / "test.dxil").read_bytes()[4:20]):
            raise ValueError("Unsigned DXIL")
    dest = Path(output) / tag
    dest.mkdir(parents=True, exist_ok=True)
    path = dest / f"{tag}-{rid}.zip"
    with zipfile.ZipFile(path, "w") as archive:
        for name, data in sorted(files.items()):
            archive.writestr(zipfile.ZipInfo(name), data, compress_type=zipfile.ZIP_DEFLATED)
            print(hashlib.sha256(data).hexdigest(), name)
    entry = ("spirv-cross" if tool == "spirv-cross" else ("bin/dxc" if rid == "linux-x64" else "dxc"))
    if rid == "win-x64":
        entry += ".exe"
    pin = dict(Tool=tool, Version=tag.removeprefix(tool + "-"), Rid=rid, Entry=entry,
               Files={key: hashlib.sha256(data).hexdigest() for key, data in sorted(files.items())
                      if not key.lower().startswith("license")})
    path.with_suffix(".json").write_text(json.dumps(pin, indent=2) + "\n", encoding="utf-8")
    print(hashlib.sha256(path.read_bytes()).hexdigest(), path.name)


if __name__ == "__main__":
    main(*sys.argv[1:])
