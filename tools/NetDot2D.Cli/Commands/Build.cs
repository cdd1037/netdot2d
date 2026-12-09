using NetDot2D.Pack;
using System.Runtime.InteropServices;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static void RequireLinux(string operation)
    {
        if (!OperatingSystem.IsLinux())
            throw new UsageException($"{operation} currently requires Linux. Use check unit, check list, or export-source on other platforms.");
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
        int i = Array.FindIndex(args, a => a.StartsWith("--", StringComparison.Ordinal));
        if (i < 0) i = args.Length;
        if (i > 3) throw new UsageException("Usage: build [full|silent|core] [OUTPUT|-] [aot|jit] [--engine-only | --pack DIR | --project DIR --scene SCENE] [--game-project FILE] [-- EXTRA ...]");
        var leading = args[..i];
        string? project = null, entry = null, game = null, exported = null;
        bool engineOnly = false;
        while (i < args.Length && args[i] != "--")
        {
            string option = args[i++];
            if ((option is "--engine-only" or "--without-game") && !engineOnly) { engineOnly = true; continue; }
            if (i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                throw new UsageException($"Expected a value after {option}.");
            string value = args[i++];
            switch (option)
            {
                case "--project" when project is null: project = Path.GetFullPath(value); break;
                case "--scene" when entry is null: entry = value; break;
                case "--game-project" when game is null: game = Path.GetFullPath(value); break;
                case "--pack" when exported is null: exported = Path.GetFullPath(value); break;
                default: throw new UsageException($"Unknown or duplicate option: {option}");
            }
        }
        var extra = i < args.Length ? args[(i + 1)..] : [];
        if (engineOnly && (project is not null || entry is not null || game is not null || exported is not null || extra.Length != 0))
            throw new UsageException("--without-game cannot be combined with game inputs.");
        if (exported is not null && (project is not null || entry is not null || extra.Length != 0))
            throw new UsageException("--pack consumes an existing export; no source export options are needed.");
        if (project is not null && entry is null) throw new UsageException("Specify --scene for an external project.");
        if (game is not null && !File.Exists(game)) throw new UsageException($"Game project not found: {game}");
        if (exported is not null && (!File.Exists(Path.Combine(exported,"Bindings.g.cs")) || !File.Exists(Path.Combine(exported,PackBinary.SceneFileName))))
            throw new UsageException("--pack needs the export directory with scene.ndb and Bindings.g.cs.");
        await Build(leading.ElementAtOrDefault(0) ?? "full",leading.ElementAtOrDefault(1),leading.ElementAtOrDefault(2) ?? "aot",
            project,entry,game,extra,exported,engineOnly);
        return 0;
    }

    private async Task<string> Build(string name, string? output, string mode, string? project = null,
        string? entry = null, string? game = null, string[]? extra = null, string? exported = null, bool engineOnly = false)
    {
        RequireLinux("Native publishing");
        var profile = name switch
        {
            "full" => Profile.Full, "silent" => Profile.Silent, "core" => Profile.Core,
            _ => throw new UsageException("The build profile must be full, silent or core.")
        };
        if (mode is not ("aot" or "jit")) throw new UsageException("The build mode must be aot or jit.");
        bool aot = mode == "aot", defaultOutput = output is null or "" or "-";
        var flavor = engineOnly ? $"engine/{name}" : name;
        var cache = Repo($".netdot2d-cache/{flavor}");
        bool replaceCache = !aot && defaultOutput;
        var destination = defaultOutput ? (aot ? Repo($"dist/{flavor}") : Path.Combine(cache,"run"))
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(output!));
        if (!replaceCache) RequireEmpty(destination);
        var parent = Path.GetDirectoryName(destination) ?? throw new UsageException("Choose an output below a filesystem root.");
        var external = aot ? Setting("NETDOT2D_BUILD_WORKSPACE") : null;
        var owned = aot && external is null ? Directory.CreateTempSubdirectory("netdot2d-").FullName : null;
        var work = aot ? owned ?? Path.GetFullPath(external!) : cache;
        var stage = Path.Combine(parent,$".netdot2d-publish.{Guid.NewGuid():N}");
        try
        {
            if (external is not null) RequireEmpty(work);
            Directory.CreateDirectory(work);
            var pack = engineOnly ? null : exported ?? Path.Combine(work,"pack");
            var stagedPack = Path.Combine(stage,"pack");
            bool audio = profile == Profile.Full, text = profile != Profile.Core;
            var flags = new HashSet<string>(StringComparer.Ordinal);
            if (audio) flags.Add("audio");
            if (text) flags.Add("text");
            foreach (var kind in new[]{"mp3","jpeg","webp","svg"}) if (Flag(kind)) flags.Add(kind);
            await Bridge(Required(audio?"SDL_BUILD_AUDIO":"SDL_BUILD_SILENT"),stage,flags,
                Setting("NETDOT2D_NATIVE_DEPS") ?? "static",Path.Combine(cache,"bridge"));

            bool copyPrograms = true;
            if (pack is not null && exported is null)
            {
                if (!aot && Directory.Exists(pack)) Directory.Delete(pack,true);
                ExportSource(project ?? Repo("samples"),entry ?? $"res://scenes/{ProfileScene(profile)}.tscn",pack,
                    ["--bridge",Path.Combine(stage,"libnetdot2d.so"), ..extra ?? []]);
                Shaders(pack);
            }
            else if (pack is not null && (Directory.Exists(Path.Combine(pack,"shader-source")) || !Directory.Exists(Path.Combine(pack,"programs"))))
            {
                Shaders(pack,Path.Combine(stagedPack,"programs"));
                copyPrograms = false;
            }
            var rid = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.X64 => "linux-x64", Architecture.Arm64 => "linux-arm64",
                _ => throw new UsageException("Native publishing supports x64 and arm64 Linux hosts.")
            };
            var publish = Path.Combine(stage,".managed-publish");
            await Run(Dotnet,["publish",Repo("src/Runtime"),"-c","Release","-m:1","-p:UseSharedCompilation=false",
                $"-p:NetDot2DText={text}",$"-p:NetDot2DAudio={audio}",
                ..(pack is null?Array.Empty<string>():[$"-p:NetDot2DPack={pack}"]),
                ..(game is null?Array.Empty<string>():[$"-p:NetDot2DGameProject={game}"]),
                "-r",rid,"--self-contained",aot?"true":"false",$"-p:PublishAot={aot}","-p:OptimizationPreference=Speed",
                "--artifacts-path",Path.Combine(work,"artifacts"),"-o",publish]);
            if (!aot)
                foreach (var file in Directory.EnumerateFiles(publish))
                    if (Path.GetExtension(file) is ".dll" or ".json") File.Move(file,Path.Combine(stage,Path.GetFileName(file)));
            File.Move(Path.Combine(publish,"NetDot2D.Runtime"),Path.Combine(stage,"netdot2d"));
            Directory.Delete(publish,true);
            if (pack is not null) CopyRuntimePack(pack,stagedPack,copyPrograms);
            if (!replaceCache) RequireEmpty(destination);
            if (Directory.Exists(destination)) Directory.Delete(destination,replaceCache);
            Directory.Move(stage,destination);
            Console.WriteLine($"Published {(engineOnly?"engine ":"")}{name} {mode}: {destination}");
            return destination;
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage,true);
            if (owned is not null && Directory.Exists(owned)) Directory.Delete(owned,true);
        }
    }

    private static void CopyRuntimePack(string pack, string target, bool copyPrograms)
    {
        Directory.CreateDirectory(target);
        File.Copy(Path.Combine(pack,PackBinary.SceneFileName),Path.Combine(target,PackBinary.SceneFileName));
        foreach (var group in copyPrograms ? new[]{"programs","textures","audio","fonts"} : ["textures","audio","fonts"])
        {
            var source = Path.Combine(pack,group);
            if (!Directory.Exists(source)) continue;
            var directory = Directory.CreateDirectory(Path.Combine(target,group)).FullName;
            foreach (var file in Directory.EnumerateFiles(source)) File.Copy(file,Path.Combine(directory,Path.GetFileName(file)));
        }
    }

    private static bool Flag(string kind) => (Setting($"NETDOT2D_{kind.ToUpperInvariant()}") ?? "OFF") switch
    {
        "ON" => true, "OFF" => false,
        _ => throw new UsageException($"NETDOT2D_{kind.ToUpperInvariant()} must be ON or OFF.")
    };

}
