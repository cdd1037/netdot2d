using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    // The game project's MSBuild target calls this with its resolved RID and NuGet package path.
    // This command prepares inputs only; it never builds or publishes a managed project.
    internal static int PrepareGame(string[] args, CancellationToken cancellation)
    {
        if (args is not [var project, var output, ..])
            throw new UsageException("dev prepare requires a Godot project and an intermediate directory.");
        string? rid = null, package = null, native = null, scene = null, notices = null, backendName = null;
        bool embed = false;
        for (int i = 2; i < args.Length; i++)
            switch (args[i])
            {
                case "--gpu-backend" when backendName is null: backendName = CommandArgs.Value(args, ref i); break;
                case "--rid" when rid is null: rid = CommandArgs.Value(args, ref i); break;
                case "--native-package" when package is null: package = CommandArgs.Value(args, ref i); break;
                case "--native-dir" when native is null: native = CommandArgs.Value(args, ref i); break;
                case "--scene" when scene is null: scene = CommandArgs.Value(args, ref i); break;
                case "--notices-output" when notices is null: notices = CommandArgs.Value(args, ref i); break;
                case "--embed-pack" when !embed: embed = true; break;
                default: throw new UsageException($"Unknown or duplicate prepare option: {args[i]}.");
            }

        var host = GetNativeTarget();
        rid ??= host.Rid;
        var backend = backendName switch
        {
            null or "vulkan" => PackGpuBackend.Vulkan,
            "d3d12" => PackGpuBackend.D3D12,
            "metal" => PackGpuBackend.Metal,
            _ => throw new UsageException("Expected GPU backend vulkan, d3d12, or metal."),
        };
        if (!backend.IsSupportedOn(rid))
            throw new UsageException($"GPU backend {backendName} cannot target {rid}. Use win-x64 for D3D12 or osx-arm64 for Metal.");
        if ((native is null) == (package is null))
            throw new UsageException("Set one NetDot2D native package or NetDot2DNativeDir.");
        if (native is not null && rid != host.Rid)
            throw new UsageException("NetDot2DNativeDir is a host bridge; use the NuGet package for cross-publishing.");
        string Bridge(NativeTarget platform) => native is not null
            ? Path.Combine(native, platform.BridgeFile)
            : Path.Combine(package!, "runtimes", platform.Rid, "native", platform.BridgeFile);

        var exporter = Bridge(host);
        var bridge = Bridge(native is null ? GetPrebuiltTarget(rid) : host);
        if (!File.Exists(exporter)) throw new UsageException($"Exporter bridge not found: {exporter}");
        if (!File.Exists(bridge)) throw new UsageException($"Target bridge not found: {bridge}");

        project = Path.GetFullPath(project);
        if (!File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException($"No project.godot in {project}.");
        output = FullPath(output);
        CheckPlayerBridge(bridge, rid, host.Rid);
        PrepareResources(project, output, scene, exporter, backend, cancellation);

        if (notices is not null || embed)
        {
            var archive = PackArchive.Read(Path.Combine(output, "payload", PackArchive.DefaultFileName));
            if (embed)
                CheckEmbeddedReaders(bridge, rid, host.Rid, archive.HasGroup("fonts"), archive.HasGroup("videos"));
            if (notices is not null)
                PublishNotices.WriteArchive(notices, Path.Combine(native ?? package!, "licenses"), archive);
        }
        return 0;
    }

    private static void PrepareResources(string project, string output, string? scene, string exporter, PackGpuBackend backend, CancellationToken cancellation)
    {
        var exports = GameSettings.Read(project).ExportArguments().ToArray();
        var shaderTarget = NetDot2D.Cli.Shaders.BackendShaders.For(backend);
        string[] tools = shaderTarget?.Executables ?? [];
        string[] options = [typeof(Workspace).Module.ModuleVersionId.ToString(),
            typeof(Godot.Image).Module.ModuleVersionId.ToString(),
            typeof(NetDot2D.Native.BridgeContract).Module.ModuleVersionId.ToString(),
            project, exporter, scene ?? "", backend.ToString(), ..tools, ..exports];
        if (PackInputs.IsCurrent(project, output, options))
        {
            Console.WriteLine("NetDot2D pack up to date");
            return;
        }

        var inputs = new PackInputs { Options = options };
        inputs.Track(Path.Combine(project, "project.godot"));
        inputs.Track(exporter);
        foreach (string tool in tools) inputs.Track(tool);

        var parent = Path.GetDirectoryName(output) ?? throw new UsageException("Invalid intermediate directory.");
        var stage = Directory.CreateDirectory(Path.Combine(parent, $".prepare-{Guid.NewGuid():N}")).FullName;
        try
        {
            var payload = Directory.CreateDirectory(Path.Combine(stage, "payload")).FullName;
            var pack = Directory.CreateDirectory(Path.Combine(stage, "export")).FullName;
            SourceExporter.ConfigureBridge(exporter);
            new SourceExporter(project, pack, inputs).Export(scene, exports);
            NetDot2D.Cli.Shaders.ShaderPack.Compile(pack, cancellation, target: shaderTarget);
            File.Move(Path.Combine(pack, "Bindings.g.cs"), Path.Combine(stage, "Bindings.g.cs"));
            var shaderSources = Path.Combine(pack, "shader-source");
            if (Directory.Exists(shaderSources)) Directory.Delete(shaderSources, recursive: true);
            PackArchive.Write(pack, Path.Combine(payload, PackArchive.DefaultFileName));
            Directory.Delete(pack, recursive: true);
            ReplacePrepared(stage, output);
            inputs.Save(output);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
    }

    private static void CheckPlayerBridge(string bridge, string rid, string hostRid)
    {
        string[] required = ["s2_open_root", "s2_font_has_char"];
        var missing = MissingBridgeExports(bridge, rid, hostRid, required);
        if (missing.Length != 0)
            throw new UsageException(
                $"NetDot2D native bridge for {rid} is missing exports: {string.Join(", ", missing)} ({bridge}). " +
                "Use matching NetDot2D packages. For a local source build, run from the checkout: " +
                "dotnet run --project tools/NetDot2D.Cli -- dev native bridge ./out/bridge --profile full --embed-sdl ogv. " +
                "Then set NetDot2DNativeDir to the absolute path of out/bridge.");
    }

    private static void CheckEmbeddedReaders(string bridge, string rid, string hostRid, bool fonts, bool videos)
    {
        List<string> required = [];
        if (fonts) required.Add("s2_font_open_reader");
        if (videos) required.Add("s2_ogv_open_reader");
        if (required.Count != 0 && MissingBridgeExports(bridge, rid, hostRid, required).Length != 0)
            throw new UsageException("Embedded fonts or OGV video need a newer native bridge. Use matching NetDot2D packages, or build a full bridge with OGV support for a source checkout.");
    }

    private static string[] MissingBridgeExports(string bridge, string rid, string hostRid, IEnumerable<string> required)
    {
        string[] missing;
        if (rid == hostRid)
        {
            nint library = NativeLibrary.Load(bridge);
            try { missing = required.Where(entry => !NativeLibrary.TryGetExport(library, entry, out _)).ToArray(); }
            finally { NativeLibrary.Free(library); }
        }
        else if (rid == "win-x64")
        {
            var exports = ReadWindowsExportNames(bridge);
            missing = required.Where(entry => !exports.Contains(entry)).ToArray();
        }
        else missing = required.Where(entry => !MacBridgeExports.Contains(bridge, "_" + entry)).ToArray();
        return missing;
    }

    // A Windows DLL cannot be loaded by a Linux/macOS exporter. Read its PE export table instead.
    private static HashSet<string> ReadWindowsExportNames(string bridge)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(bridge));
            var header = pe.PEHeaders.PEHeader;
            if (header is null || pe.PEHeaders.CoffHeader.Machine != Machine.Amd64)
                throw new BadImageFormatException("Expected a Windows x64 PE file.");
            var exports = new HashSet<string>(StringComparer.Ordinal);
            var table = header.ExportTableDirectory;
            if (table.Size == 0) return exports;
            var directory = pe.GetSectionData(table.RelativeVirtualAddress).GetReader();
            directory.Offset = 24; // IMAGE_EXPORT_DIRECTORY.NumberOfNames
            int count = directory.ReadInt32();
            directory.ReadInt32(); // AddressOfFunctions
            int namesRva = directory.ReadInt32();
            if (count < 0) throw new BadImageFormatException("Invalid export name count.");
            if (count == 0) return exports;
            var names = pe.GetSectionData(namesRva).GetReader();
            if (count > names.Length / sizeof(int)) throw new BadImageFormatException("Truncated export name table.");
            for (int i = 0; i < count; i++)
            {
                var name = pe.GetSectionData(names.ReadInt32()).GetReader();
                var bytes = new List<byte>(32);
                byte value;
                while ((value = name.ReadByte()) != 0) bytes.Add(value);
                exports.Add(System.Text.Encoding.ASCII.GetString(bytes.ToArray()));
            }
            return exports;
        }
        catch (Exception error) when (error is BadImageFormatException or ArgumentOutOfRangeException)
        {
            throw new UsageException($"Invalid Windows native bridge: {bridge}: {error.Message}");
        }
    }

    private static void ReplacePrepared(string stage, string output)
    {
        if (Directory.Exists(output))
        {
            foreach (var file in Directory.EnumerateFiles(stage, "*", SearchOption.AllDirectories))
            {
                var previous = Path.Combine(output, Path.GetRelativePath(stage, file));
                if (SameBytes(file, previous)) File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(previous));
            }
            Directory.Delete(output, recursive: true);
        }
        Directory.Move(stage, output);
    }

    private static bool SameBytes(string left, string right)
    {
        if (!File.Exists(right) || new FileInfo(left).Length != new FileInfo(right).Length) return false;
        using var a = File.OpenRead(left);
        using var b = File.OpenRead(right);
        Span<byte> x = stackalloc byte[4096], y = stackalloc byte[4096];
        int count;
        while ((count = a.ReadAtLeast(x, x.Length, false)) != 0)
        {
            b.ReadExactly(y[..count]);
            if (!x[..count].SequenceEqual(y[..count])) return false;
        }
        return true;
    }
}
