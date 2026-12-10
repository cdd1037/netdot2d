using System.Runtime.InteropServices;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static readonly string[] OptionalCodecs = ["mp3", "jpeg", "webp", "svg", "xiph_vorbis", "ogv"];
    private static readonly string[] Features = ["audio", "text", ..OptionalCodecs];
    private sealed record NativeTarget(string Rid, string Preset, string BridgeFile, string ExeSuffix,
        string[] CMakeArchitecture);

    private sealed record BridgeRequest(NativeTarget Target, string BuildDirectory, string Output,
        IReadOnlySet<string> Features, string? PrebuiltSdl, bool EmbedSdl);

    private static NativeTarget GetPrebuiltTarget(string rid) => rid switch
    {
        "win-x64" => new(rid, "", "netdot2d.dll", ".exe", []),
        "linux-x64" => new(rid, "", "libnetdot2d.so", "", []),
        "osx-arm64" => new(rid, "", "libnetdot2d.dylib", "", []),
        _ => throw new UsageException($"No prebuilt bridge for {rid}. Supported: win-x64, linux-x64, osx-arm64. Use --build-native for a local source build.")
    };

    private async Task StagePrebuiltBridge(NativeTarget host, NativeTarget target, string? hostDir,
        string destination, string stage, bool notices)
    {
        var version = File.ReadAllText(Repo("tools/nuget/prebuilt-native-version.txt")).Trim();
        var work = Path.Combine(stage, ".native-restore");
        await Run(Dotnet, ["msbuild", Repo("tools/nuget/PrebuiltBridge.csproj"), "-nologo", "-restore",
            "-t:StageBridge", $"-p:ArtifactsPath={work}", $"-p:BridgeVersion={version}",
            $"-p:BridgeHostRid={host.Rid}", $"-p:BridgeHostFile={host.BridgeFile}", $"-p:BridgeHostDir={hostDir}",
            $"-p:BridgeTargetRid={target.Rid}", $"-p:BridgeTargetFile={target.BridgeFile}",
            $"-p:BridgeTargetDir={destination}", $"-p:BridgeIncludeNotices={notices}"]);
        if (Directory.Exists(work)) Directory.Delete(work, true);
    }

    private static NativeTarget GetNativeTarget()
    {
        string architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => throw new UsageException("Native publishing requires an x64 or arm64 .NET SDK.")
        };
        if (OperatingSystem.IsWindows())
            return new($"win-{architecture}", "windows-msvc-release", "netdot2d.dll", ".exe",
                RuntimeInformation.ProcessArchitecture == RuntimeInformation.OSArchitecture
                    ? [] : ["-A", architecture == "x64" ? "x64" : "ARM64"]);
        if (OperatingSystem.IsMacOS())
            return new($"osx-{architecture}", "macos-appleclang-release", "libnetdot2d.dylib", "",
                [$"-DCMAKE_OSX_ARCHITECTURES={(architecture == "x64" ? "x86_64" : "arm64")}"]);
        if (OperatingSystem.IsLinux())
            return new($"linux-{architecture}", "linux-release", "libnetdot2d.so", "", []);
        throw new UsageException("Native publishing supports Linux, Windows and macOS hosts.");
    }

    internal async Task<int> NativeCommand(string[] args)
    {
        switch (args)
        {
            case ["bridge", var destination, ..var options] when !destination.StartsWith('-'):
                var target = GetNativeTarget();
                string? sdl = null, profile = null;
                bool embedSdl = false;
                var flags = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < options.Length; i++)
                {
                    string value = options[i];
                    if (value == "--embed-sdl" && !embedSdl) embedSdl = true;
                    else if (value == "--sdl" && sdl is null) sdl = CommandArgs.Value(options, ref i);
                    else if (value == "--profile" && profile is null) profile = CommandArgs.Value(options, ref i);
                    else if (!Features.Contains(value) || !flags.Add(value))
                        throw new UsageException($"Unknown or duplicate bridge option: {value}");
                }
                if (embedSdl && sdl is not null) throw new UsageException("--embed-sdl builds SDL from source and cannot be combined with --sdl.");
                if (profile is not null)
                {
                    if (flags.Contains("audio") || flags.Contains("text"))
                        throw new UsageException("--profile replaces the positional audio and text options.");
                    flags.UnionWith(ProfileFeatures(ParseProfile(profile)));
                }
                if (!flags.Contains("audio") && flags.Any(RequiresAudio))
                    throw new UsageException("The mp3, xiph_vorbis and ogv features require audio.");
                var path = Path.GetFullPath(destination);
                var scratch = Directory.CreateTempSubdirectory("netdot2d-native-").FullName;
                try
                {
                    await BuildBridge(new(target, scratch, path, flags, sdl, embedSdl));
                }
                finally { Directory.Delete(scratch, recursive: true); }
                return 0;
            case ["sdl", var source, var build, ..var sdlOptions] when sdlOptions is [] or ["audio"]:
                return await BuildSdl(Path.GetFullPath(source), Path.GetFullPath(build), sdlOptions.Length == 1);
            default:
                throw new UsageException("See dev --help for native commands.");
        }
    }

    private async Task BuildBridge(BridgeRequest request)
    {
        var target = request.Target;
        var build = request.BuildDirectory;
        var native = Repo("tools/native");
        var features = new HashSet<string>(request.Features, StringComparer.Ordinal);
        bool audio = features.Contains("audio");
        foreach (string codec in OptionalCodecs)
            if ((!RequiresAudio(codec) || audio) && !features.Contains(codec) && CodecEnabled(codec))
                features.Add(codec);
        var sdl = request.EmbedSdl ? null : request.PrebuiltSdl ??
            (audio ? Setting("SDL_BUILD_AUDIO") : Setting("SDL_BUILD_SILENT") ?? Setting("SDL_BUILD_AUDIO"));
        var options = new List<string>
        {
            CMakeValue("NETDOT2D_SDL_SRC", Absolute(Setting("SDL_SRC")) ?? ""),
            CMakeValue("NETDOT2D_SDL_BUILD", Absolute(sdl) ?? ""),
            CMakeFlag("NETDOT2D_EMBED_SDL", request.EmbedSdl),
            CMakeValue("NETDOT2D_DIALOG", Setting("NETDOT2D_DIALOG") ?? "ON"),
            CMakeValue("NETDOT2D_NATIVE_DEPS", Setting("NETDOT2D_NATIVE_DEPS") ?? "static"),
            CMakeValue("NETDOT2D_NATIVE_SOURCE_ROOT", Absolute(Setting("NETDOT2D_NATIVE_SOURCE_ROOT")) ?? ""),
            CMakeOverride("NETDOT2D_NATIVE_DOWNLOAD_CACHE", Absolute(Setting("NETDOT2D_NATIVE_DOWNLOAD_CACHE"))),
            CMakeOverride("NETDOT2D_GCC_LTO_JOBS", Setting("NETDOT2D_GCC_LTO_JOBS"))
        };
        foreach (var feature in Features)
            options.Add(CMakeFlag($"NETDOT2D_{feature.ToUpperInvariant()}",features.Contains(feature)));

        await Run(CMake, ["--preset", target.Preset, "-B", build, ..target.CMakeArchitecture, ..options], native);
        await CompileNative(build,native);
        await Run(CMake, ["--install", build, "--config", "Release", "--prefix", request.Output,
            ..(OperatingSystem.IsWindows() ? Array.Empty<string>() : ["--strip"])], native);
    }

    private static string? Absolute(string? path) => path is null ? null : Path.GetFullPath(path);
    private static bool RequiresAudio(string feature) => feature is "mp3" or "xiph_vorbis" or "ogv";
    private static bool CodecEnabled(string codec)
    {
        string variable = $"NETDOT2D_{codec.ToUpperInvariant()}";
        return Setting(variable) switch
        {
            null or "OFF" => false,
            "ON" => true,
            _ => throw new UsageException($"{variable} must be ON or OFF.")
        };
    }

    private static string CMakeValue(string option, string value) => $"-D{option}={value}";
    // The CLI owns these overrides, but CMake owns their defaults. Without -U an
    // unset environment variable silently keeps the last value in CMakeCache.txt.
    private static string CMakeOverride(string option, string? value) =>
        value is null ? $"-U{option}" : CMakeValue(option, value);

    private static string CMakeFlag(string option, bool enabled) => CMakeValue(option, enabled ? "ON" : "OFF");

    private Task<int> CompileNative(string build, string? work = null) =>
        Run(CMake, ["--build", build, "--config", "Release", "--parallel", Setting("JOBS") ?? "4"], work);

    private async Task<int> BuildSdl(string source, string build, bool audio)
    {
        var target = GetNativeTarget();
        await Run(CMake, ["-S", source, "-B", build, ..target.CMakeArchitecture, "-DCMAKE_BUILD_TYPE=Release",
            "-DNETDOT2D_SDL_STANDALONE=ON", CMakeFlag("NETDOT2D_AUDIO",audio),
            $"-DNETDOT2D_DIALOG={Setting("NETDOT2D_DIALOG") ?? "ON"}",
            "-C", Repo("tools/native/NativeSdl.cmake"), "-DSDL_SHARED=ON", "-DSDL_STATIC=OFF"]);
        return await CompileNative(build);
    }
}
