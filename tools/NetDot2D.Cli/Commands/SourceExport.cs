using NetDot2D.Cli.Authoring;
using NetDot2D.Pack;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    private static string ScenePath(string path)
    {
        if (!path.StartsWith("res://", StringComparison.Ordinal)) path = "res://" + path.Replace('\\', '/');
        if (!PackResourcePath.Canonical(path) || !path.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase))
            throw new UsageException($"Expected a .tscn path relative to the Godot project: {path}");
        return path;
    }

    public int ExportCommand(string[] args)
    {
        var (options, extra) = CommandArgs.Split(args);
        string? directory = null, output = null, bridge = null, entry = null;
        bool includeNotices = false;
        int start = 0;
        if (options is [var first, ..] && !first.StartsWith('-') && !first.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase))
            directory = options[start++];
        if (start < options.Length && !options[start].StartsWith('-')) entry = ScenePath(options[start++]);
        for (int i = start; i < options.Length; i++)
        {
            switch (options[i])
            {
                case "-o" or "--output" when output is null: output = CommandArgs.Value(options, ref i); break;
                case "--include-notices" when !includeNotices: includeNotices = true; break;
                case "--bridge" when bridge is null: bridge = CommandArgs.Value(options, ref i); break;
                default: throw new UsageException($"Unknown or duplicate option: {options[i]}. Use export --help.");
            }
        }
        if (output is null) throw new UsageException("Specify the export directory with -o.");
        var project = GameDirectory(directory);
        output = FullPath(output);
        RequireEmpty(output);
        bridge ??= Setting("NETDOT2D_EXPORT_BRIDGE");
        SourceExporter.ConfigureBridge(bridge);
        var parent = Path.GetDirectoryName(output) ?? throw new UsageException("Choose an export directory below a filesystem root.");
        var work = Directory.CreateDirectory(Path.Combine(parent,$".netdot2d-export.{Guid.NewGuid():N}")).FullName;
        try
        {
            new SourceExporter(project, work).Export(entry, extra);
            if (includeNotices) PublishNotices.Write(work, nativeNotices: null, pack: work);
            RequireEmpty(output);
            if (Directory.Exists(output)) Directory.Delete(output);
            Directory.Move(work,output);
            return 0;
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work,recursive:true); }
    }
}
