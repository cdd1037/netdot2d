"""Repackage the pinned Silk.NET shaderc redistributable; do not build it."""
import hashlib
import io
from pathlib import Path
import sys
import urllib.request
import zipfile

VERSION = "2.23.0"
PACKAGE = "silk.net.shaderc.native"
NUPKG_SHA256 = "50f67d5ebaefe97bd55f9b0eed4044f57c925675d55100d35a51718ccab948be"
LIBRARIES = {
    "win-x64": "shaderc_shared.dll",
    "linux-x64": "libshaderc_shared.so",
    "osx-arm64": "libshaderc_shared.dylib",
}


def package(output, nupkg):
    if nupkg is None:
        url = f"https://api.nuget.org/v3-flatcontainer/{PACKAGE}/{VERSION}/{PACKAGE}.{VERSION}.nupkg"
        with urllib.request.urlopen(url, timeout=60) as response:
            data = response.read(32 * 1024 * 1024)
    else:
        data = nupkg.read_bytes()
    if hashlib.sha256(data).hexdigest() != NUPKG_SHA256:
        raise ValueError("Unexpected SHA-256 for the upstream NuGet package")
    output.mkdir(parents=True, exist_ok=True)
    assets = []
    with zipfile.ZipFile(io.BytesIO(data)) as source:
        for rid, library in LIBRARIES.items():
            asset = output / f"shaderc-{VERSION}-{rid}.zip"
            with zipfile.ZipFile(asset, "w", compression=zipfile.ZIP_DEFLATED) as archive:
                def add(name, contents):
                    archive.writestr(zipfile.ZipInfo(name), contents, compress_type=zipfile.ZIP_DEFLATED)

                add(library, source.read(f"runtimes/{rid}/native/{library}"))
                add("licenses/UPSTREAM.txt", (
                    f"Unmodified binary from {PACKAGE} {VERSION} (Apache-2.0).\n"
                    f"https://www.nuget.org/packages/{PACKAGE}/{VERSION}\n"
                    f"Original NuGet SHA-256: {NUPKG_SHA256}\n"
                ))
                add("licenses/Silk.NET.Shaderc.Native.nuspec", source.read("Silk.NET.Shaderc.Native.nuspec"))
                for notice in sorted(Path(__file__).with_name("licenses").glob("*.txt")):
                    add(f"licenses/{notice.name}", notice.read_bytes())
            assets.append(asset)
    (output / "SHA256SUMS.txt").write_text("".join(
        f"{hashlib.sha256(asset.read_bytes()).hexdigest()}  {asset.name}\n" for asset in assets
    ), encoding="ascii")


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Usage: package.py OUTPUT_DIR [UPSTREAM_NUPKG]")
    package(Path(sys.argv[1]), Path(sys.argv[2]) if len(sys.argv) == 3 else None)
