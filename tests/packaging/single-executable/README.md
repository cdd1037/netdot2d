# Single executable publishing experiment

This prototype is for a Linux ELF apphost. It does not change the default
CLI player publishing flow, native NuGet, renderer or resource pack format.

1. Publish a .NET game that references the prebuilt engine NuGet and its
   transitive Native package. Use a self-contained release with
   `PublishSingleFile=true` and `IncludeNativeLibrariesForSelfExtract=true`.
2. Export the game and bundle the runtime resources into an ordinary
   `.ndpack`, as before. Do not include the generated C# build input in the
   runtime resource directory. Where the NuGet publish emits notices as
   sidecars, preserve them in the archive and make them available through
   the game's credits or notices UI. The proof reads the preserved text
   through `res://licenses/`.
3. Run the experimental CLI command `dev pack embed ELF NDpack OUTPUT`.
   It appends the unchanged archive and a short versioned trailer without
   touching the .NET host and bundle offsets. The input apphost and input
   pack are left alone.

Startup checks for an explicit pack argument first, then for an archive in
its own ELF file, then for sibling `pack.ndpack` and `pack/`. The embedded
archive is a bounded slice of the apphost. Resource entries retain absolute
positions for the native font and OGV file-slice APIs. The assets are not
copied out of the executable. .NET still extracts bundled native libraries
to its normal cache before loading them; a cache directory writable by the
player is needed.

## Run the proof

Linux x64, Vulkan, FFmpeg, .NET SDK 10, and a local feed containing the
prebuilt Native NuGet are required. The test packs an experimental managed
NuGet into that feed. Use a scratch feed, optionally including the RID
runtime packages for offline runs.

```sh
bash tests/packaging/single-executable/check.sh /path/to/feed 0.2.0-preview.1
```

Set `NETDOT2D_SINGLE_OFFLINE=true` when the matching .NET runtime packs are
already available. The proof starts from an otherwise empty release
directory with only the executable. It compares the exact capture pixels
and PCM from embedded and standalone packs, checks the extracted bridge,
and checks that no pack, scene, font or video has been extracted by .NET.

A Windows version needs an embedding scheme or trailer locator that stays
valid when the final PE is signed. macOS continues to use its existing app
bundle with the platform assets; neither format is implemented here.
