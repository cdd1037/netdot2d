using System.Diagnostics;

namespace NetDot2D.Cli;

internal sealed partial class Workspace(string root, CancellationToken cancellation)
{
    public static string FindRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "samples", "project.godot")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "src", "Runtime")))
                    return dir.FullName;
        throw new UsageException("Run the tool from a NetDot2D checkout.");
    }

    private string Repo(string relative) => Path.Combine(root, relative);
    private static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
    private static string Required(string name) => Setting(name) ?? throw new UsageException($"Set {name} first.");
    private static string Dotnet => Setting("DOTNET_HOST_PATH") ?? "dotnet";
    private static string Python => Setting("PYTHON") ?? (OperatingSystem.IsWindows() ? "python" : "python3");
    private static string CMake => Setting("CMAKE") ?? "cmake";

    private async Task<int> Run(string program, IEnumerable<string> arguments, string? work = null,
        int timeoutSeconds = 0, IReadOnlyDictionary<string, string>? env = null)
    {
        cancellation.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(program) { WorkingDirectory = work ?? root, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        if (env is not null)
            foreach (var (key, value) in env) start.Environment[key] = value;
        using var process = Process.Start(start) ?? throw new ToolException($"Could not start {program}.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        if (timeoutSeconds > 0) limit.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            await process.WaitForExitAsync();
            cancellation.ThrowIfCancellationRequested();
            throw new ToolException($"{program} exceeded {timeoutSeconds} seconds.", 124);
        }
        if (process.ExitCode != 0)
            throw new ToolException($"{Path.GetFileName(program)} exited with code {process.ExitCode}.", process.ExitCode);
        return 0;
    }

    private async Task Sync(string source, string target, params string[] keep) =>
        await Run(Python, [Repo("tools/build/sync.py"), source, target, ..keep]);

    private static void RequireEmpty(string directory)
    {
        if (File.Exists(directory) || (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()))
            throw new UsageException($"Output directory must be empty: {directory}");
    }

    public async Task<int> Export(string project, string entry, string pack, string[] extra)
    {
        project = Path.GetFullPath(project);
        pack = Path.GetFullPath(pack);
        RequireEmpty(pack);
        if (!entry.StartsWith("res://", StringComparison.Ordinal) || !entry.EndsWith(".tscn", StringComparison.Ordinal))
            throw new UsageException("The entry scene must be a res:// .tscn path.");
        if (!File.Exists(Path.Combine(project, "export", "Export.tscn")) ||
            Directory.GetFiles(project, "*.csproj").Length != 1)
            throw new UsageException("The Godot project needs one root .csproj and export/Export.tscn, with the exporter's shared Pack.cs source.");
        var godot = Required("GODOT");
        await Run(Dotnet, ["build", Directory.GetFiles(project, "*.csproj").Single(), "-m:1", "-p:UseSharedCompilation=false"]);
        await Run(godot, ["--headless", "--path", project, "--editor", "--import"], timeoutSeconds: 90);
        return await Run(godot, ["--headless", "--path", project, "res://export/Export.tscn", "--", entry, pack, ..extra],
            timeoutSeconds: 90);
    }

    public int Shaders(string pack)
    {
        try { NetDot2D.Cli.Shaders.ShaderPack.Compile(pack, cancellation); }
        catch (System.Text.Json.JsonException e) { throw new ToolException($"Invalid scene.json: {e.Message}"); }
        return 0;
    }
}
