using System.Diagnostics;

namespace NetDot2D.Cli;

internal sealed partial class Workspace(string root, CancellationToken cancellation)
{
    private bool IsInstalled => root == ToolEngine;
    private static string ToolEngine => Path.Combine(AppContext.BaseDirectory, "engine");
    private static bool HasEngine(string path) => File.Exists(Path.Combine(path, "src", "Runtime", "NetDot2D.Runtime.csproj"));

    public static string FindRoot()
    {
        if (HasEngine(ToolEngine)) return ToolEngine;
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (HasEngine(dir.FullName) && File.Exists(Path.Combine(dir.FullName, "tools", "native", "CMakeLists.txt")))
                    return dir.FullName;
        throw new UsageException("Run the tool from a NetDot2D checkout.");
    }

    private string Repo(string relative) => Path.Combine(root, relative);

    private static string? FindGodotProject()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "project.godot"))) return dir.FullName;
        return null;
    }

    private void RequireCheckout(string command)
    {
        if (IsInstalled) throw new UsageException($"{command} requires a NetDot2D source checkout.");
    }
    private static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
    private static string Dotnet => Setting("DOTNET_HOST_PATH") ?? "dotnet";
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
