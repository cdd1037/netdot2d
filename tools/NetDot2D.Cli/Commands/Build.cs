using NetDot2D.Pack;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private enum Profile { Full, Silent, Core }
    private sealed record BuildRequest
    {
        public Profile Profile { get; init; } = Profile.Full;
        public string? Output { get; init; }
        public bool Aot { get; init; }
        public bool Player { get; init; }
        public string? Rid { get; init; }
        public string? MoltenVk { get; init; }
        public bool EngineOnly { get; init; }
        public bool BuildNative { get; init; }
        public bool EmbedSdl { get; init; }
        public bool IncludeNotices { get; init; }
        public string? Project { get; init; }
        public string? Scene { get; init; }
        public string? GameProject { get; init; }
        public string? Pack { get; init; }
        public string[] Extra { get; init; } = [];
    }

    private static string ProfileScene(Profile profile) => profile switch
    {
        Profile.Full => "Mainline",
        Profile.Silent => "TextMain",
        _ => "ShaderMain"
    };

    private static Profile ParseProfile(string value) => value switch
    {
        "full" => Profile.Full, "silent" => Profile.Silent, "core" => Profile.Core,
        _ => throw new UsageException("The build profile must be full, silent or core.")
    };

    private static HashSet<string> ProfileFeatures(Profile profile)
    {
        var features = new HashSet<string>(StringComparer.Ordinal);
        if (profile == Profile.Full) features.Add("audio");
        if (profile != Profile.Core) features.Add("text");
        return features;
    }

    public async Task<int> BuildCommand(string[] args)
    {
        string? project = null, entry = null, game = null, exported = null, output = null, profile = null, moltenVk = null, rid = null;
        bool engineOnly = false, aot = false, buildNative = false, embedSdl = false, includeNotices = false, player = false;
        var (options, extra) = CommandArgs.Split(args);
        for (int i = 0; i < options.Length; i++)
        {
            string option = options[i];
            switch (option)
            {
                case "--without-game" when !engineOnly: engineOnly = true; break;
                case "--player" when !player: player = true; break;
                case "--rid" when rid is null: rid = CommandArgs.Value(options, ref i); break;
                case "--moltenvk" when moltenVk is null: moltenVk = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--aot" when !aot: aot = true; break;
                case "--build-native" when !buildNative: buildNative = true; break;
                case "--include-notices" when !includeNotices: includeNotices = true; break;
                case "--embed-sdl" when !embedSdl: embedSdl = true; break;
                case "-o" or "--output" when output is null: output = CommandArgs.Value(options, ref i); break;
                case "--profile" when profile is null: profile = CommandArgs.Value(options, ref i); break;
                case "--project" when project is null: project = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--scene" when entry is null: entry = CommandArgs.Value(options, ref i); break;
                case "--game-project" when game is null: game = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                case "--pack" when exported is null: exported = Path.GetFullPath(CommandArgs.Value(options, ref i)); break;
                default: throw new UsageException($"Unknown or duplicate option: {option}. Use build --help.");
            }
        }
        if (engineOnly && player) throw new UsageException("--player cannot be combined with --without-game.");
        if (engineOnly && (project is not null || entry is not null || game is not null || exported is not null || extra.Length != 0))
            throw new UsageException("--without-game cannot be combined with game inputs.");
        if (exported is not null && (project is not null || entry is not null || extra.Length != 0))
            throw new UsageException("--pack consumes an existing export; no source export options are needed.");
        if (project is not null && entry is null) throw new UsageException("Specify --scene for an external project.");
        if (game is not null && !File.Exists(game)) throw new UsageException($"Game project not found: {game}");
        if (exported is not null && (!File.Exists(Path.Combine(exported,"Bindings.g.cs")) || !File.Exists(Path.Combine(exported,PackBinary.SceneFileName))))
            throw new UsageException("--pack needs the export directory with scene.ndb and Bindings.g.cs.");
        await Build(new BuildRequest
        {
            Profile = profile is null ? Profile.Full : ParseProfile(profile),
            Output = output, Aot = aot, Player = player, Rid = rid, MoltenVk = moltenVk, EngineOnly = engineOnly,
            BuildNative = buildNative, EmbedSdl = embedSdl, IncludeNotices = includeNotices,
            Project = project, Scene = entry, GameProject = game, Pack = exported, Extra = extra
        });
        return 0;
    }

    private async Task<string> Build(BuildRequest request)
    {
        var profile = request.Profile;
        var name = profile.ToString().ToLowerInvariant();
        bool aot = request.Aot;
        bool player = request.Player;
        bool buildNative = request.BuildNative || request.EmbedSdl;
        var host = GetNativeTarget();
        var target = request.Rid is null || request.Rid == host.Rid ? host : GetPrebuiltTarget(request.Rid);
        if (buildNative && target.Rid != host.Rid)
            throw new UsageException("--build-native and --embed-sdl build for the current host only.");
        if (aot && target.Rid.Split('-')[0] != host.Rid.Split('-')[0])
            throw new UsageException("Native AOT requires the .NET SDK to run on the target operating system.");
        if (!buildNative) _ = GetPrebuiltTarget(target.Rid);
        bool macPlayer = player && target.Rid.StartsWith("osx-", StringComparison.Ordinal);
        if (request.MoltenVk is not null && !macPlayer)
            throw new UsageException("--moltenvk is only available for macOS player builds.");
        string? moltenVk = macPlayer ? PlayerDistribution.FindMoltenVk(request.MoltenVk) : null;
        bool defaultOutput = request.Output is null;
        var variant = request.EmbedSdl ? $"{name}-embedded-sdl" : request.BuildNative ? $"{name}-native" : name;
        var flavor = request.EngineOnly ? $"engine/{variant}" : variant;
        var cache = Repo(OperatingSystem.IsLinux() && target.Rid == host.Rid
            ? $".netdot2d-cache/{flavor}"
            : $".netdot2d-cache/{target.Rid}/{flavor}");
        bool replaceCache = !player && !aot && defaultOutput;
        var destination = defaultOutput ? (player ? Repo($"dist/player/{target.Rid}/{flavor}") : aot ? Repo($"dist/{flavor}") : Path.Combine(cache,"run"))
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.Output!));
        if (!replaceCache) RequireEmpty(destination);
        var parent = Path.GetDirectoryName(destination) ?? throw new UsageException("Choose an output below a filesystem root.");
        var external = aot ? Setting("NETDOT2D_BUILD_WORKSPACE") : null;
        var owned = aot && external is null ? Directory.CreateTempSubdirectory("netdot2d-").FullName : null;
        var work = aot ? owned ?? Path.GetFullPath(external!) : cache;
        var stage = Path.Combine(parent,$".netdot2d-publish.{Guid.NewGuid():N}");
        var distribution = player ? new PlayerDistribution(stage, defaultOutput ? "NetDot2D" : Path.GetFileName(destination), target.Rid) : null;
        var payload = distribution?.Payload ?? stage;
        try
        {
            if (external is not null) RequireEmpty(work);
            Directory.CreateDirectory(work);
            var pack = request.EngineOnly ? null : request.Pack ?? Path.Combine(work,"pack");
            var stagedPack = Path.Combine(payload,"pack");
            var flags = ProfileFeatures(profile);
            bool audio = flags.Contains("audio"), text = flags.Contains("text");
            string exportBridge = Path.Combine(payload, host.BridgeFile);
            if (buildNative)
                await BuildBridge(new(target, Path.Combine(cache,"bridge"), payload, flags, null, request.EmbedSdl));
            else
            {
                var hostDir = target.Rid != host.Rid && pack is not null && request.Pack is null
                    ? Path.Combine(stage, ".export-bridge") : null;
                await StagePrebuiltBridge(host, target, hostDir, payload, stage, request.IncludeNotices);
                if (hostDir is not null) exportBridge = Path.Combine(hostDir, host.BridgeFile);
            }

            bool copyPrograms = true;
            if (pack is not null && request.Pack is null)
            {
                var export = aot ? pack : Path.Combine(work,".export-"+Guid.NewGuid().ToString("N"));
                try
                {
                    // The exporter exits before the staged libraries are moved (Windows locks loaded DLLs).
                    await Run(Dotnet,[typeof(Program).Assembly.Location,"export",
                        request.Project ?? Repo("samples"),request.Scene ?? $"res://scenes/{ProfileScene(profile)}.tscn","-o",export,
                        "--bridge",exportBridge,"--", ..request.Extra]);
                    Shaders(export);
                    if (!aot)
                    {
                        // MSBuild tracks these inputs by timestamp. Keep it when the generated bytes match.
                        PreserveTimestamp(pack,export,"Bindings.g.cs");
                        PreserveTimestamp(pack,export,PackBinary.SceneFileName);
                        if (Directory.Exists(pack)) Directory.Delete(pack,true);
                        Directory.Move(export,pack);
                    }
                }
                finally { if (!aot && Directory.Exists(export)) Directory.Delete(export,true); }
            }
            else if (pack is not null && (Directory.Exists(Path.Combine(pack,"shader-source")) || !Directory.Exists(Path.Combine(pack,"programs"))))
            {
                Shaders(pack,Path.Combine(stagedPack,"programs"));
                copyPrograms = false;
            }
            if (pack is not null && Directory.Exists(Path.Combine(pack,"videos")))
            {
                if (!audio) throw new UsageException("An exported video pack requires --profile full.");
                if (buildNative && !CodecEnabled("ogv"))
                    throw new UsageException("A native source build with video requires NETDOT2D_OGV=ON.");
            }
            var exportBridgeDir = Path.Combine(stage, ".export-bridge");
            if (Directory.Exists(exportBridgeDir)) Directory.Delete(exportBridgeDir, true);
            var publish = Path.Combine(stage,".managed-publish");
            var nativeNotices = Path.Combine(payload,"licenses");
            await Run(Dotnet,["publish",Repo("src/Runtime"),"-c","Release","-m:1","-p:UseSharedCompilation=false",
                $"-p:NetDot2DText={text}",$"-p:NetDot2DAudio={audio}",
                ..(pack is null?Array.Empty<string>():[$"-p:NetDot2DPack={pack}"]),
                ..(request.GameProject is null?Array.Empty<string>():[$"-p:NetDot2DGameProject={request.GameProject}"]),
                ..(player && request.IncludeNotices ? [$"-p:NetDot2DPlayerNoticeDir={nativeNotices}"] : Array.Empty<string>()),
                "-r",target.Rid,"--self-contained",(aot || player)?"true":"false",$"-p:PublishAot={aot}",$"-p:NetDot2DPlayerBuild={player}",
                $"-p:NetDot2DPrebuiltBridge={!buildNative}","-p:OptimizationPreference=Speed",
                "--artifacts-path",Path.Combine(work,"artifacts"),"-o",publish]);
            var appHost = "NetDot2D.Runtime"+target.ExeSuffix;
            File.Move(Path.Combine(publish,appHost),Path.Combine(payload,"netdot2d"+target.ExeSuffix));
            if (target.ExeSuffix.Length == 0 && !OperatingSystem.IsWindows())
                PlayerDistribution.MakeExecutable(Path.Combine(payload,"netdot2d"));
            if (!aot && player)
                foreach (var entry in Directory.GetFileSystemEntries(publish))
                {
                    var path = Path.Combine(payload,Path.GetFileName(entry));
                    if (Directory.Exists(entry)) Directory.Move(entry,path);
                    else File.Move(entry,path);
                }
            else if (!aot)
                foreach (var file in Directory.EnumerateFiles(publish))
                    if (Path.GetExtension(file) is ".dll" or ".json") File.Move(file,Path.Combine(payload,Path.GetFileName(file)));
            Directory.Delete(publish,true);
            if (pack is not null) CopyRuntimePack(pack,stagedPack,copyPrograms);
            distribution?.Finish(moltenVk, request.IncludeNotices, nativeNotices);
            if (request.IncludeNotices) PublishNotices.Write(stage, nativeNotices, pack is null ? null : stagedPack);
            if (Directory.Exists(nativeNotices)) Directory.Delete(nativeNotices, recursive:true);
            if (player && OperatingSystem.IsWindows() && target.ExeSuffix.Length == 0)
                PlayerDistribution.ArchiveUnixPlayer(stage, Path.GetFileName(destination));
            if (!replaceCache) RequireEmpty(destination);
            if (Directory.Exists(destination)) Directory.Delete(destination,replaceCache);
            Directory.Move(stage,destination);
            Console.WriteLine($"Published {(player?"player ":request.EngineOnly?"engine ":"")}{variant} {(aot ? "aot" : "jit")}: {destination}");
            return destination;
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage,true);
            if (owned is not null && Directory.Exists(owned)) Directory.Delete(owned,true);
        }
    }

    private static void PreserveTimestamp(string previous, string staged, string name)
    {
        var old = new FileInfo(Path.Combine(previous,name));
        if (!old.Exists) return;
        var fresh = new FileInfo(Path.Combine(staged,name));
        if (old.Length != fresh.Length) return;
        using (var a = old.OpenRead())
        using (var b = fresh.OpenRead())
        {
            Span<byte> left = stackalloc byte[4096], right = stackalloc byte[4096];
            int count;
            while ((count = a.ReadAtLeast(left, left.Length, false)) > 0)
            {
                b.ReadExactly(right[..count]);
                if (!left[..count].SequenceEqual(right[..count])) return;
            }
        }
        fresh.LastWriteTimeUtc = old.LastWriteTimeUtc;
    }

    private static void CopyRuntimePack(string pack, string target, bool copyPrograms)
    {
        Directory.CreateDirectory(target);
        File.Copy(Path.Combine(pack,PackBinary.SceneFileName),Path.Combine(target,PackBinary.SceneFileName));
        foreach (var group in copyPrograms ? new[]{"programs","textures","audio","fonts","videos"} : ["textures","audio","fonts","videos"])
        {
            var source = Path.Combine(pack,group);
            if (!Directory.Exists(source)) continue;
            var directory = Directory.CreateDirectory(Path.Combine(target,group)).FullName;
            foreach (var file in Directory.EnumerateFiles(source))
            {
                var name = Path.GetFileName(file);
                // Older exports wrote this notice next to the font; publishing handles it separately now.
                if (group == "fonts" && name == "OpenSans-OFL.txt") continue;
                File.Copy(file,Path.Combine(directory,name));
            }
        }
    }

}
