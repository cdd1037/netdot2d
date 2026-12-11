# JIT and Native AOT single-executable publishing experiment

This prototype is for Linux x64 ELF. It does not change the default CLI
player publishing flow, native NuGet, renderer, or standalone resource
pack format.

1. Build a self-contained game referencing the prebuilt engine NuGet and its
   Native package. For JIT, publish with `PublishSingleFile=true` to bundle
   the managed application. Do **not** enable
   `IncludeNativeLibrariesForSelfExtract`: NetDot2D will package and load
   the same native bridge in both modes. For AOT, use the Native AOT
   executable; it does not need the JIT bundler.
2. Export runtime assets to an ordinary `.ndpack`. Compile the generated C#
   separately. Keep applicable license texts available, for example under
   the pack's `res://licenses/` path and in a game notices view.
3. Run `dev pack embed ELF NDPACK BRIDGE OUTPUT`. Only `OUTPUT` ships. The
   command appends the intact archive, a Brotli-compressed copy of the
   prebuilt native bridge, and a small length/checksum trailer. The
   original apphost, original archive and bridge are not overwritten.
   For an optional AOT/UPX build, compress the AOT host before this step.

Startup checks for an explicit pack argument first, then an archive within
its own executable, then sibling `pack.ndpack` and `pack/`. The resources
are always read from bounded slices, including the native font and OGV
streaming paths. The bridge is loaded only from the running executable,
never from an external resource pack. NetDot2D decompresses the bridge
into a private per-user cache, verifies the bytes against the recorded
length and SHA-256, and uses the same loader for JIT and AOT. Nothing
extracts the game resource archive. A cache on a filesystem that can load
shared libraries is required. The digest detects corruption and keys the
cache; it is not a signature of the executable.

## Run the proof

Linux x64, Vulkan, FFmpeg, .NET SDK 10, an AOT-capable C toolchain, and a
local feed containing the prebuilt Native NuGet are required. The test
packs one experimental managed NuGet into that feed. Use a scratch feed,
optionally including the matching .NET runtime, linker and AOT packages.

```sh
bash tests/packaging/single-executable/check.sh /path/to/feed 0.2.0-preview.1
```

Set `NETDOT2D_SINGLE_OFFLINE=true` to use only the local feed, or
`NETDOT2D_AOT_CC=gcc` to select GCC when Clang is not installed. Each
published game directory starts with only its executable. The test
compares exact JIT and AOT capture pixels and PCM, verifies both cached
bridges against the original prebuilt native library, and tests an explicit
external resource override without adding a loose bridge.

Windows needs an embedding scheme or locator that stays valid when the
final PE is signed. macOS continues to use its existing app bundle with
platform assets. Neither format is implemented in this experiment.

## Linux x64 comparison

Same OGV/PNG/font fixture, resource archive (200,465 bytes, with notices),
and prebuilt bridge (5,308,552 bytes before compression):

| One file to ship | Executable bytes |
| --- | ---: |
| JIT, trimmed with .NET bundle compression | 16,385,135 |
| Native AOT | 8,683,418 |
| Native AOT with UPX 5.3.1 applied to the host before embedding | 4,811,326 |

All three played the video without a loose shared library. JIT and AOT
write the same checked native payload and reuse it across modes. Exact
capture pixels and PCM matched. UPX is not applied to the JIT bundle.
