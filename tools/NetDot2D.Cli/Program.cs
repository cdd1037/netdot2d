namespace NetDot2D.Cli;

internal static class Program
{
    private const string Help = """
        NetDot2D
          build   Build a game or the engine (JIT by default).
          export  Export a Godot source scene without building a game.
          check   Run tests (unit tests by default).
          dev     Low-level native, shader and pack tools.

        Use <command> --help for options.
        """;

    internal const string BuildHelp = """
        build [-o DIR] [--rid RID] [--player] [--build-native | --embed-sdl] [--aot]
              [--include-notices] [--profile full|silent|core]
              [--project DIR --scene SCENE | --pack DIR | --without-game]
              [--game-project FILE] [-- EXTRA ...]
        With no game inputs, builds the sample. --pack takes an existing export.
        By default uses the prebuilt native package (win-x64, linux-x64, osx-arm64).
        --build-native builds the bridge from source on the current host. --embed-sdl also builds from source.
        --player publishes a self-contained game. Use --moltenvk FILE for a macOS player if MoltenVK is not installed locally.
        """;

    internal const string ExportHelp = """
        export PROJECT SCENE -o DIR [--bridge FILE] [--include-notices] [-- EXTRA ...]
        EXTRA: extra scene paths, --texture or --shader with a res:// path.
        """;

    internal const string CheckHelp = """
        check [unit | smoke | list [MODULE_OR_PATH] | probe NAME_OR_PATH [ARG ...] | release]
        Examples: check list ui/input; check probe workflow/SourceEntry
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
            var tool = new Workspace(Workspace.FindRoot(), cancel.Token);
            var rest = args[1..];
            return args[0] switch
            {
                "build" => await tool.BuildCommand(rest),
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
        "build" => BuildHelp, "export" => ExportHelp,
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
