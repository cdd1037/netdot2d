using System.Diagnostics;

namespace NetDot2D.Cli;

internal sealed partial class Workspace(string? root, CancellationToken cancellation)
{
    public static string? FindRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "src", "Runtime", "NetDot2D.Runtime.csproj")) &&
                    File.Exists(Path.Combine(dir.FullName, "tools", "native", "CMakeLists.txt")))
                    return dir.FullName;
        return null;
    }

    private string Repo(string relative) => Path.Combine(root!, relative);

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private static string GameDirectory(string? directory)
    {
        var project = directory is null ? FindGodotProject() : FullPath(directory);
        if (project is null || !File.Exists(Path.Combine(project, "project.godot")))
            throw new UsageException("Run from a Godot project or pass the directory containing project.godot.");
        return project;
    }

    private static string? FindGodotProject()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "project.godot"))) return dir.FullName;
        return null;
    }

    private void RequireCheckout(string command)
    {
        if (root is null) throw new UsageException($"{command} requires a NetDot2D source checkout.");
    }
    private static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
    private static string Dotnet => Setting("DOTNET_HOST_PATH") ?? "dotnet";
    private static string CMake => Setting("CMAKE") ?? "cmake";

    private async Task<int> Run(string program, IEnumerable<string> arguments, string? work = null,
        int timeoutSeconds = 0, IReadOnlyDictionary<string, string>? env = null)
    {
        cancellation.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(program) { WorkingDirectory = work ?? root ?? Environment.CurrentDirectory, UseShellExecute = false };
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

    private static void RequireEmpty(string directory)
    {
        if (File.Exists(directory) || (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any()))
            throw new UsageException($"Output directory must be empty: {directory}");
    }

    public int RebuildBuiltinShaders(string output)
    {
        NetDot2D.Cli.Shaders.ShaderPack.RebuildBuiltins(output, cancellation);
        return 0;
    }

    public int Shaders(string pack, string? programs = null)
    {
        NetDot2D.Cli.Shaders.ShaderPack.Compile(pack, cancellation, programs);
        return 0;
    }
}
