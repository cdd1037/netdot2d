using NetDot2D.Cli.Authoring;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    public int ExportCommand(string[] args)
    {
        var (options, extra) = CommandArgs.Split(args);
        if (options is not [var project, ..] || project.StartsWith('-'))
            throw new UsageException(Program.ExportHelp);
        string? output = null, bridge = null, entry = null;
        bool includeNotices = false;
        int start = 1;
        if (options.Length > 1 && !options[1].StartsWith('-')) entry = options[start++];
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
        project = Path.GetFullPath(project);
        output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        RequireEmpty(output);
        if (!File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException("The source project must contain project.godot.");
        bridge ??= Setting("NETDOT2D_EXPORT_BRIDGE");
        SourceExporter.ConfigureBridge(bridge);
        var parent = Path.GetDirectoryName(output) ?? throw new UsageException("Choose an export directory below a filesystem root.");
        var work = Directory.CreateDirectory(Path.Combine(parent,$".netdot2d-export.{Guid.NewGuid():N}")).FullName;
        try
        {
            new SourceExporter(project,work).Export(entry,[.. GameSettings.Read(project).ExportArguments(), .. extra]);
            if (includeNotices) PublishNotices.Write(work, nativeNotices: null, pack: work);
            RequireEmpty(output);
            if (Directory.Exists(output)) Directory.Delete(output);
            Directory.Move(work,output);
            return 0;
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work,recursive:true); }
    }
}
