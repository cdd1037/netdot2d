namespace NetDot2D.Cli;

internal static class Program
{
    private const string Help = """
        NetDot2D
          run      Build and launch the current game.
          build    Build a development copy without launching.
          publish  Create a self-contained player package.
          export   Export Godot scenes for inspection.
          check    Run checks from a NetDot2D checkout.
          dev      Low-level native, shader and pack tools.

        Run from your Godot project, or use --project DIR. Use <command> --help for options.
        """;

    internal const string RunHelp = """
        run [--project DIR] [--game-project FILE] [--scene res://PATH] [-- GAME_ARGS ...]
        Run the game project's normal .NET entry point.
        """;

    internal const string BuildHelp = """
        build [--project DIR] [--game-project FILE] [-o DIR] [--rid RID] [-- MSBUILD_ARGS ...]
        Build the game project with the .NET SDK. Use --scene to override its Godot entry scene.
        """;

    internal const string PublishHelp = """
        publish [--project DIR] [--game-project FILE] [-o DIR] [--rid RID] [-- MSBUILD_ARGS ...]
        Publishes the game project itself, including its standard .NET settings and targets.
        For example: publish -- -p:PublishProfile=Folder
        """;

    internal const string ExportHelp = """
        export PROJECT [SCENE] -o DIR [--bridge FILE] [--include-notices] [-- EXTRA ...]
        SCENE defaults to the Godot project’s main scene.
        EXTRA: extra scene paths, --texture or --shader with a res:// path.
        """;

    internal const string CheckHelp = """
        check [unit | smoke | list [MODULE_OR_PATH] | probe NAME_OR_PATH [ARG ...] | release]
        Examples: check list ui/input; check probe workflow/SourceEntry
        PlayerRelease checks the local Linux package by default; see check probe PlayerRelease --help.
        check release runs the Linux runtime comparison, not cross-platform packaging.
        """;

    private const string DevHelp = """
        dev native bridge OUTPUT [--sdl DIR | --embed-sdl] [--profile full|silent|core | [audio] [text]]
                          [mp3 jpeg webp svg xiph_vorbis ogv ...]
        dev native sdl SOURCE OUTPUT [audio]
        dev shaders setup [ZIP]
        dev shaders PACK
        dev shaders rebuild OUTPUT_ZIP
        dev pack inspect INPUT OUTPUT
        dev pack encode INPUT OUTPUT
        dev pack bundle PACK_DIR OUTPUT
        dev pack embed ELF NDPACK BRIDGE OUTPUT
        """;

    public static async Task<int> Main(string[] args)
    {
        if (args is [] || args[0] is "-h" or "--help")
        {
            Console.WriteLine(Help);
            return 0;
        }
        if (args is [var command, "-h" or "--help"] && HelpFor(command) is {} help)
        {
            Console.WriteLine(help);
            return 0;
        }
        if (args is ["dev", "native" or "shaders" or "pack", "-h" or "--help"]
            or ["dev", "native", "bridge" or "sdl", "-h" or "--help"]
            or ["dev", "shaders", "setup" or "rebuild", "-h" or "--help"]
            or ["dev", "pack", "inspect" or "encode" or "embed", "-h" or "--help"])
            return ShowDevHelp();
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            if (args is ["dev", "shaders", "setup", .. var source])
            {
                if (source.Length > 1) throw new UsageException("Usage: dev shaders setup [ZIP]");
                await Shaders.ShadercTool.Setup(source.FirstOrDefault(), cancel.Token);
                return 0;
            }
            if (args is ["dev", "prepare", .. var prepare])
                return Workspace.PrepareGame(prepare, cancel.Token);
            var tool = new Workspace(Workspace.FindRoot(), cancel.Token);
            var rest = args[1..];
            return args[0] switch
            {
                "run" or "build" or "publish" => await tool.BuildCommand(args[0], rest),
                "export" => tool.ExportCommand(rest),
                "check" => await tool.Check(rest),
                "dev" => await RunDev(tool, rest),
                _ => throw new UsageException($"Unknown command: {args[0]}. Use --help.")
            };
        }
        catch (UsageException e) { Console.Error.WriteLine(e.Message); return 2; }
        catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
        catch (ToolException e) { Console.Error.WriteLine(e.Message); return e.ExitCode; }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException or System.Text.Json.JsonException)
        { Console.Error.WriteLine(e.Message); return 1; }
    }
    private static string? HelpFor(string command) => command switch
    {
        "run" => RunHelp, "build" => BuildHelp, "publish" => PublishHelp, "export" => ExportHelp,
        "check" => CheckHelp, "dev" => DevHelp, _ => null
    };

    private static async Task<int> RunDev(Workspace tool, string[] args) => args switch
    {
        [] => ShowDevHelp(),
        ["native", ..var rest] => await tool.NativeCommand(rest),
        ["shaders", "rebuild", var output] => tool.RebuildBuiltinShaders(Path.GetFullPath(output)),
        ["shaders", var pack] => tool.Shaders(Path.GetFullPath(pack)),
        ["pack", "bundle", var input, var output] => BundlePack(input, output),
        ["pack", "embed", var host, var pack, var bridge, var output] => EmbedPack(host,pack,bridge,output),
        ["pack", var operation, var input, var output] => PackInspection.Run(operation, input, output),
        _ => throw new UsageException(DevHelp)
    };

    private static int BundlePack(string directory, string output)
    {
        NetDot2D.Pack.PackArchive.Write(directory, output);
        return 0;
    }

    private static int EmbedPack(string executable,string pack,string bridge,string output)
    {
        NetDot2D.Pack.PackArchive.EmbedInExecutable(executable,pack,bridge,output);
        return 0;
    }

    private static int ShowDevHelp()
    {
        Console.WriteLine(DevHelp);
        return 0;
    }

}

internal sealed class UsageException(string message) : Exception(message);
internal sealed class ToolException(string message, int exitCode = 1) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
