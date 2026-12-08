using System.Runtime.InteropServices;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static void RequireLinux(string operation)
    {
        if (!OperatingSystem.IsLinux())
            throw new UsageException($"{operation} currently requires Linux. Use check unit, check list, or export on other platforms.");
    }

    private enum Profile { Full, Silent, Core }
    private static string ProfileScene(Profile profile) => profile switch
    {
        Profile.Full => "Mainline",
        Profile.Silent => "TextMain",
        _ => "ShaderMain"
    };

    public async Task<int> BuildCommand(string[] args)
    {
        if (args.Length > 3) throw new UsageException("Usage: build [full|silent|core] [OUTPUT|-] [aot|jit]");
        await Build(args.ElementAtOrDefault(0) ?? "full", args.ElementAtOrDefault(1), args.ElementAtOrDefault(2) ?? "aot");
        return 0;
    }

    private async Task<string> Build(string name, string? output, string mode)
    {
        RequireLinux("Native publishing");
        var profile = name switch
        {
            "full" => Profile.Full, "silent" => Profile.Silent, "core" => Profile.Core,
            _ => throw new UsageException("The build profile must be full, silent or core.")
        };
        if (mode is not ("aot" or "jit")) throw new UsageException("The build mode must be aot or jit.");
        var cache = Repo($".netdot2d-cache/{name}");
        var defaultOutput = mode == "jit" ? Path.Combine(cache, "run") : Repo($"dist/{name}");
        var destination = output is null or "" or "-" ? defaultOutput : Path.GetFullPath(output);
        if (mode != "jit" || destination != defaultOutput) RequireEmpty(destination);
        var external = mode == "aot" ? Setting("NETDOT2D_BUILD_WORKSPACE") : null;
        var owned = mode == "aot" && external is null ? Directory.CreateTempSubdirectory("netdot2d-").FullName : null;
        var work = mode == "jit" ? cache : owned ?? Path.GetFullPath(external!);
        string? scan = null;
        try
        {
            if (external is not null) RequireEmpty(work);
            var project = Path.Combine(work, "GodotDemo");
            var pack = Path.Combine(work, "pack");
            Directory.CreateDirectory(work);
            scan = Path.Combine(work, $"scan.{Guid.NewGuid():N}");
            await Sync(Repo("samples"), project);
            await Sync(Repo("src/Contract"), Path.Combine(work, "src", "Contract"));
            await Export(project, $"res://scenes/{ProfileScene(profile)}.tscn", scan, []);
            Shaders(scan);
            await Sync(scan, pack);
            var audio = profile == Profile.Full;
            var text = profile != Profile.Core;
            var modeDeps = Setting("NETDOT2D_NATIVE_DEPS") ?? "static";
            var sdl = Required(audio ? "SDL_BUILD_AUDIO" : "SDL_BUILD_SILENT");
            var features = new HashSet<string>(StringComparer.Ordinal);
            if (audio) features.Add("audio");
            if (text) features.Add("text");
            foreach (var kind in new[] { "mp3", "jpeg", "webp", "svg" })
                if (Flag(kind)) features.Add(kind);
            await Bridge(sdl, destination, features, modeDeps, Path.Combine(cache, "bridge"));
            var licenses = Path.Combine(scan, "licenses");
            Directory.CreateDirectory(licenses);
            CollectLicenses(licenses, features, modeDeps == "static");
            await Sync(licenses, Path.Combine(destination, "licenses"));
            var rid = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "linux-x64",
                Architecture.Arm64 => "linux-arm64",
                _ => throw new UsageException("Native publishing supports x64 and arm64 Linux hosts.")
            };
            string[] common = [Repo("src/Runtime"), "-c", "Release", "-m:1", "-p:UseSharedCompilation=false",
                $"-p:NetDot2DPack={pack}", $"-p:NetDot2DText={text}", $"-p:NetDot2DAudio={audio}"];
            var publish = Path.Combine(work, "runtime");
            var aot = mode == "aot";
            await Run(Dotnet, ["publish", ..common, "-r", rid, "--self-contained", aot ? "true" : "false",
                $"-p:PublishAot={aot}", "-p:OptimizationPreference=Speed",
                "--artifacts-path", Path.Combine(work, "artifacts"), "-o", publish]);
            if (!aot)
                foreach (var file in Directory.EnumerateFiles(publish))
                    if (Path.GetExtension(file) is ".dll" or ".json")
                        File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
            File.Copy(Path.Combine(publish, "NetDot2D.Runtime"), Path.Combine(destination, "netdot2d"), overwrite: true);
            await Sync(pack, Path.Combine(destination, "pack"), "scene.json", "programs", "textures", "audio", "fonts");
            Console.WriteLine($"Published {name} {mode}: {destination}");
            return destination;
        }
        finally
        {
            if (scan is not null && Directory.Exists(scan)) Directory.Delete(scan, true);
            if (owned is not null && Directory.Exists(owned)) Directory.Delete(owned, true);
        }
    }

    private static bool Flag(string kind) => (Setting($"NETDOT2D_{kind.ToUpperInvariant()}") ?? "OFF") switch
    {
        "ON" => true, "OFF" => false,
        _ => throw new UsageException($"NETDOT2D_{kind.ToUpperInvariant()} must be ON or OFF.")
    };

    private static string PngSource() => Path.GetFullPath(Setting("LIBPNG_SRC") ?? Path.Combine(Required("NETDOT2D_GODOT_SRC"), "thirdparty", "libpng"));

    private void CollectLicenses(string directory, HashSet<string> features, bool statically)
    {
        void Copy(string from, string to) => File.Copy(from, Path.Combine(directory, to));
        void Vendor(string from, string to) => Copy(Path.Combine(Required("NETDOT2D_GODOT_SRC"), "thirdparty", from), to);
        Copy(Path.Combine(Required("SDL_SRC"), "LICENSE.txt"), "SDL3.txt");
        Copy(Path.Combine(PngSource(), "LICENSE"), "libpng.txt");
        if (statically)
        {
            Vendor("zlib/LICENSE", "zlib.txt");
            if (features.Contains("text"))
            {
                Vendor("harfbuzz/COPYING", "harfbuzz.txt");
                Vendor("freetype/FTL.TXT", "freetype.txt");
                Vendor("brotli/LICENSE", "brotli.txt");
            }
            if (features.Contains("jpeg"))
            {
                Vendor("libjpeg-turbo/LICENSE.md", "libjpeg-turbo.txt");
                Vendor("libjpeg-turbo/README.ijg", "libjpeg-ijg.txt");
            }
            if (features.Contains("webp")) Vendor("libwebp/COPYING", "libwebp.txt");
        }
        if (features.Contains("svg")) Vendor("thorvg/LICENSE", "thorvg.txt");
        if (features.Contains("audio") && features.Contains("mp3"))
            Copy(Repo("src/native/vendor/dr_mp3-LICENSE.txt"), "dr_mp3-LICENSE.txt");
    }
}
