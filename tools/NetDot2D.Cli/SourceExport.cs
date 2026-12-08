using NetDot2D.Cli.Authoring;

namespace NetDot2D.Cli;

internal sealed partial class Workspace
{
    public int ExportSource(string project, string entry, string output, string[] options)
    {
        project = Path.GetFullPath(project);
        output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
        RequireEmpty(output);
        if (!File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException("The source project must contain project.godot.");
        var extra = new List<string>();
        string? bridge = null;
        for (int i=0; i<options.Length; i++)
        {
            if (options[i] != "--bridge") { extra.Add(options[i]); continue; }
            if (bridge is not null || ++i == options.Length)
                throw new UsageException("Specify --bridge FILE once.");
            bridge = options[i];
        }
        bridge ??= Setting("NETDOT2D_EXPORT_BRIDGE");
        SourceExporter.ConfigureBridge(bridge);
        var parent = Path.GetDirectoryName(output) ?? throw new UsageException("Choose an export directory below a filesystem root.");
        var work = Directory.CreateDirectory(Path.Combine(parent,$".netdot2d-export.{Guid.NewGuid():N}")).FullName;
        try
        {
            new SourceExporter(project,work).Export(entry,extra.ToArray());
            RequireEmpty(output);
            if (Directory.Exists(output)) Directory.Delete(output);
            Directory.Move(work,output);
            return 0;
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work,recursive:true); }
    }
}
