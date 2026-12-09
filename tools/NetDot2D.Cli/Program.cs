namespace NetDot2D.Cli;

internal static class Program
{
    private const string Help = """
        NetDot2D development tool
          build [full|silent|core] [OUTPUT|-] [aot|jit] [--without-game | --pack DIR | --project DIR --scene SCENE]
              [--game-project FILE] [-- EXTRA ...]
          export-source PROJECT_DIR res://Scene.tscn OUTPUT [--bridge FILE] [EXTRA ...]
          pack inspect INPUT OUTPUT
          pack encode INPUT OUTPUT
          shaders PACK_DIR
          shaders --rebuild-builtins OUTPUT_ZIP
          native bridge SDL_BUILD OUTPUT [audio] [text] [mp3] [jpeg] [webp] [svg]
          native sdl SDL_SOURCE BUILD_DIR [audio]
          check [unit|smoke|release|list [MODULE]|probe NAME [ARG ...]]
        """;

    public static async Task<int> Main(string[] args)
    {
        if (args is [] || args[0] is "-h" or "--help")
        {
            Console.WriteLine(Help);
            return 0;
        }
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            var tool = new Workspace(Workspace.FindRoot(), cancel.Token);
            var rest = args[1..];
            return args[0] switch
            {
                "build" => await tool.BuildCommand(rest),
                "export-source" when rest.Length >= 3 => tool.ExportSource(rest[0], rest[1], rest[2], rest[3..]),
                "shaders" when rest is ["--rebuild-builtins", var output] => tool.RebuildBuiltinShaders(Path.GetFullPath(output)),
                "shaders" when rest.Length == 1 => tool.Shaders(Path.GetFullPath(rest[0])),
                "pack" when rest is [var operation, var input, var destination] => PackInspection.Run(operation, input, destination),
                "native" => await tool.NativeCommand(rest),
                "check" => await tool.Check(rest),
                _ => throw new UsageException(Help)
            };
        }
        catch (UsageException e) { Console.Error.WriteLine(e.Message); return 2; }
        catch (OperationCanceledException) { Console.Error.WriteLine("Cancelled."); return 130; }
        catch (ToolException e) { Console.Error.WriteLine(e.Message); return e.ExitCode; }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException or System.Text.Json.JsonException)
        { Console.Error.WriteLine(e.Message); return 1; }
    }
}

internal sealed class UsageException(string message) : Exception(message);
internal sealed class ToolException(string message, int exitCode = 1) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
