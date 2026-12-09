using System.Runtime.InteropServices;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static readonly string[] Features = ["audio", "text", "mp3", "jpeg", "webp", "svg"];
    private sealed record NativeTarget(string Rid, string Preset, string BridgeFile, string ExeSuffix,
        string[] CMakeArchitecture);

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
            case ["bridge", var sdl, var destination, ..var flags]:
                var target = GetNativeTarget();
                if (flags.Any(flag => !Features.Contains(flag))) throw new UsageException("Unknown native feature.");
                var path = Path.GetFullPath(destination);
                var scratch = Directory.CreateTempSubdirectory("netdot2d-native-").FullName;
                try
                {
                    await Bridge(target, sdl, path, flags.ToHashSet(StringComparer.Ordinal),
                        Setting("NETDOT2D_NATIVE_DEPS") ?? "static", scratch);
                }
                finally { Directory.Delete(scratch, recursive: true); }
                return 0;
            case ["sdl", var source, var build, ..var options] when options is [] or ["audio"]:
                return await BuildSdl(Path.GetFullPath(source), Path.GetFullPath(build), options.Length == 1);
            default:
                throw new UsageException("Usage: native bridge SDL_BUILD OUTPUT [audio|text|mp3|jpeg|webp|svg ...] | native sdl SDL_SOURCE BUILD_DIR [audio]");
        }
    }

    private async Task Bridge(NativeTarget target, string sdl, string output, IReadOnlySet<string> features, string deps, string build)
    {
        var native = Repo("tools/native");
        var source = Setting("NETDOT2D_NATIVE_SOURCE_ROOT");
        var cache = Setting("NETDOT2D_NATIVE_DOWNLOAD_CACHE");
        var ltoJobs = Setting("NETDOT2D_GCC_LTO_JOBS");
        var sdlBuild = Path.GetFullPath(sdl);
        string sdlLocation = OperatingSystem.IsLinux()
            ? $"-DNETDOT2D_SDL_BUILD={sdlBuild}"
            : $"-DSDL3_DIR={sdlBuild}";
        var options = Features.Select(kind => $"-DNETDOT2D_{kind.ToUpperInvariant()}={(features.Contains(kind) ? "ON" : "OFF")}");
        await Run(CMake, ["--preset", target.Preset, "-B", build, ..target.CMakeArchitecture,
            $"-DNETDOT2D_SDL_SRC={Path.GetFullPath(Required("SDL_SRC"))}", sdlLocation, $"-DNETDOT2D_NATIVE_DEPS={deps}",
            $"-DNETDOT2D_NATIVE_SOURCE_ROOT={(source is null ? "" : Path.GetFullPath(source))}",
            ..(cache is null ? Array.Empty<string>() : [$"-DNETDOT2D_NATIVE_DOWNLOAD_CACHE={Path.GetFullPath(cache)}"]),
            ..(ltoJobs is null ? Array.Empty<string>() : [$"-DNETDOT2D_GCC_LTO_JOBS={ltoJobs}"]), ..options], native);
        await Run(CMake, ["--build", build, "--config", "Release", "--parallel", Setting("JOBS") ?? "4"], native);
        await Run(CMake, ["--install", build, "--config", "Release", "--prefix", output,
            ..(OperatingSystem.IsWindows() ? Array.Empty<string>() : ["--strip"])], native);
    }

    private async Task<int> BuildSdl(string source, string build, bool audio)
    {
        var target = GetNativeTarget();
        List<string> flags = ["-DSDL_SHARED=ON", "-DSDL_STATIC=OFF", "-DSDL_TEST_LIBRARY=OFF", "-DSDL_TESTS=OFF",
            $"-DSDL_AUDIO={(audio ? "ON" : "OFF")}", "-DSDL_CAMERA=OFF", "-DSDL_JOYSTICK=OFF", "-DSDL_HAPTIC=OFF",
            "-DSDL_SENSOR=OFF", "-DSDL_RENDER=OFF", "-DSDL_POWER=OFF",
            $"-DSDL_DIALOG={(Setting("NETDOT2D_DIALOG") ?? "ON")}", "-DSDL_GPU=ON", "-DSDL_VULKAN=ON"];
        if (OperatingSystem.IsLinux())
            flags.AddRange([$"-DSDL_ALSA={(audio ? "ON" : "OFF")}", "-DSDL_WAYLAND=OFF", "-DSDL_X11=ON", "-DSDL_X11_XTEST=OFF",
                "-DSDL_OPENGL=OFF", "-DSDL_OPENGLES=OFF"]);
        await Run(CMake, ["-S", source, "-B", build, ..target.CMakeArchitecture, "-DCMAKE_BUILD_TYPE=Release", ..flags]);
        return await Run(CMake, ["--build", build, "--config", "Release", "--parallel", Setting("JOBS") ?? "4"]);
    }
}
