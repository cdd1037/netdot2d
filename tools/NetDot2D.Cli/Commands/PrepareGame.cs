using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;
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
        string? rid = null, package = null, native = null, scene = null;
        bool notices = false, embed = false;
        for (int i = 2; i < args.Length; i++)
            switch (args[i])
            {
                case "--rid" when rid is null: rid = CommandArgs.Value(args, ref i); break;
                case "--native-package" when package is null: package = CommandArgs.Value(args, ref i); break;
                case "--native-dir" when native is null: native = CommandArgs.Value(args, ref i); break;
                case "--scene" when scene is null: scene = CommandArgs.Value(args, ref i); break;
                case "--include-notices" when !notices: notices = true; break;
                case "--embed-pack" when !embed: embed = true; break;
                default: throw new UsageException($"Unknown or duplicate prepare option: {args[i]}.");
            }

        var host = GetNativeTarget();
        rid ??= host.Rid;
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
        var libraries = native is null ? [] : Directory.EnumerateFiles(native)
            .Where(x => Path.GetFileName(x).StartsWith("libSDL3.so", StringComparison.Ordinal) ||
                Path.GetFileName(x) is "SDL3.dll" or "libSDL3.dylib").Order(StringComparer.Ordinal).ToArray();
        var licenseDir = Path.Combine(native ?? package!, "licenses");
        var licenses = notices && Directory.Exists(licenseDir)
            ? Directory.GetFiles(licenseDir, "*.txt").Order(StringComparer.Ordinal).ToArray() : [];
        string[] options = [typeof(Workspace).Module.ModuleVersionId.ToString(),
            typeof(Godot.Image).Module.ModuleVersionId.ToString(),
            typeof(NetDot2D.Native.BridgeContract).Module.ModuleVersionId.ToString(),
            project, rid, exporter, bridge, scene ?? "", notices.ToString(), ..libraries, ..licenses];
        bool validateEmbedded = embed && rid == host.Rid;
        if (PackInputs.IsCurrent(project, output, options))
        {
            if (validateEmbedded)
            {
                var existing = PackArchive.Read(Path.Combine(output, "payload", PackArchive.DefaultFileName));
                CheckEmbeddedReaders(bridge, existing.HasGroup("fonts"), existing.HasGroup("videos"));
            }
            Console.WriteLine("NetDot2D pack up to date");
            return 0;
        }

        var inputs = new PackInputs { Options = options };
        foreach (var file in new[] { Path.Combine(project, "project.godot"), Path.Combine(project, "netdot2d.json"), exporter, bridge }
            .Concat(libraries).Concat(licenses))
            inputs.Track(file);

        var parent = Path.GetDirectoryName(output) ?? throw new UsageException("Invalid intermediate directory.");
        var stage = Directory.CreateDirectory(Path.Combine(parent, $".prepare-{Guid.NewGuid():N}")).FullName;
        try
        {
            var payload = Directory.CreateDirectory(Path.Combine(stage, "payload")).FullName;
            var pack = Directory.CreateDirectory(Path.Combine(stage, "export")).FullName;
            SourceExporter.ConfigureBridge(exporter);
            new SourceExporter(project, pack, inputs).Export(scene, GameSettings.Read(project).ExportArguments().ToArray());
            if (validateEmbedded)
                CheckEmbeddedReaders(bridge, HasAssets(pack, "fonts"), HasAssets(pack, "videos"));
            NetDot2D.Cli.Shaders.ShaderPack.Compile(pack, cancellation);
            File.Move(Path.Combine(pack, "Bindings.g.cs"), Path.Combine(stage, "Bindings.g.cs"));
            var shaderSources = Path.Combine(pack, "shader-source");
            if (Directory.Exists(shaderSources)) Directory.Delete(shaderSources, recursive: true);
            File.Copy(bridge, Path.Combine(payload, Path.GetFileName(bridge)));
            foreach (var library in libraries)
                File.Copy(library, Path.Combine(payload, Path.GetFileName(library)));
            if (notices) PublishNotices.Write(payload, licenseDir, pack);
            PackArchive.Write(pack, Path.Combine(payload, PackArchive.DefaultFileName));
            Directory.Delete(pack, recursive: true);
            ReplacePrepared(stage, output);
            inputs.Save(output);
            return 0;
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
    }

    private static bool HasAssets(string pack, string group)
    {
        var directory = Path.Combine(pack, group);
        return Directory.Exists(directory) && Directory.EnumerateFiles(directory).Any();
    }

    private static void CheckEmbeddedReaders(string bridge, bool fonts, bool videos)
    {
        if (!fonts && !videos) return;
        var library = NativeLibrary.Load(bridge);
        try
        {
            if ((fonts && !NativeLibrary.TryGetExport(library, "s2_font_open_reader", out _)) ||
                (videos && !NativeLibrary.TryGetExport(library, "s2_ogv_open_reader", out _)))
                throw new UsageException("Embedded fonts or OGV video need a newer native bridge. Build a full bridge with OGV support and set NetDot2DNativeDir.");
        }
        finally { NativeLibrary.Free(library); }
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
