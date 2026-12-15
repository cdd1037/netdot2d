using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed record CaptureOptions(string Output, bool ProbeScenes, string? Audio, Vector2I[] Sizes);

internal sealed record LaunchOptions(string Pack, string[] GameArgs, CaptureOptions? Capture)
{
    internal const string EmbeddedPack = "-";
    public const string Help = """
        Usage: Game [GAME_ARGS]
               Game capture OUTPUT [OPTIONS] [-- GAME_ARGS]
        Loads the embedded resources, pack.ndpack or pack/ beside the application.
        Use Game capture --help for capture options.
        """;
    public const string CaptureHelp = "Usage: Game capture [PACK] OUTPUT [--probe scenes] [--audio FILE] [--size WxH[,WxH]] [-- GAME_ARGS]";

    public static LaunchOptions Parse(string[] args, string? applicationDirectory, bool hasEmbeddedPack = false)
    {
        int split = Array.IndexOf(args, "--");
        string[] gameArgs = split >= 0 ? args[(split + 1)..] : [];
        if (split >= 0) args = args[..split];
        if (args is [var pack] && !pack.StartsWith('-') && pack != "capture")
            return new(pack, gameArgs, null);
        string DefaultPack() => hasEmbeddedPack ? EmbeddedPack :
            (applicationDirectory is null ? null : FindBundledPack(applicationDirectory))
            ?? throw new ArgumentException("No embedded resources, pack.ndpack or pack/ beside the application. Build the game or provide a pack.");
        if (args.Length == 0) return new(DefaultPack(), gameArgs, null);
        if (args is not ["capture", _, ..])
            throw new ArgumentException(args is ["capture", ..] ? CaptureHelp : Help);
        int outputIndex = args.Length >= 3 && !args[2].StartsWith('-') ? 2 : 1;
        string output = args[outputIndex];
        if (string.IsNullOrWhiteSpace(output) || output.StartsWith('-')) throw new ArgumentException(CaptureHelp);
        string directory = outputIndex == 2 ? args[1] : DefaultPack();
        if (string.IsNullOrWhiteSpace(directory) || (directory.StartsWith('-') && (directory != EmbeddedPack || !hasEmbeddedPack)))
            throw new ArgumentException(CaptureHelp);

        string? audio = null;
        bool probeScenes = false;
        Vector2I[] sizes = [];
        for (int i = outputIndex + 1; i < args.Length; i++)
        {
            string option = args[i];
            if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith('-'))
                throw new ArgumentException($"Expected a value after {option}.");
            string value = args[++i];
            switch (option)
            {
                case "--audio" when audio is null: audio = value; break;
                case "--probe" when !probeScenes:
                    if (value != "scenes") throw new ArgumentException("Expected --probe scenes.");
                    probeScenes = true;
                    break;
                case "--size" when sizes.Length == 0: sizes = Array.ConvertAll(value.Split(','), ParseSize); break;
                default: throw new ArgumentException($"Unknown or duplicate capture option: {option}");
            }
        }
        if (sizes.Length > 0 && (audio is not null || probeScenes))
            throw new ArgumentException("--size cannot be combined with --probe or --audio.");
        return new(directory, gameArgs, new(output, probeScenes, audio, sizes));
    }

    private static string? FindBundledPack(string applicationDirectory)
    {
        var archive = Path.Combine(applicationDirectory, PackArchive.DefaultFileName);
        if (File.Exists(archive)) return archive;
        var directory = Path.Combine(applicationDirectory, "pack");
        return File.Exists(Path.Combine(directory, PackBinary.SceneFileName)) ? directory : null;
    }

    private static Vector2I ParseSize(string size)
    {
        if (size.Split('x') is not [var w, var h] || !int.TryParse(w, out int width) ||
            !int.TryParse(h, out int height) || width is <1 or >4096 || height is <1 or >4096)
            throw new ArgumentException("--size expects WIDTHxHEIGHT within 1–4096.");
        return new(width, height);
    }
}
