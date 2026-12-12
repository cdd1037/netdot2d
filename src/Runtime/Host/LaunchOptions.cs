using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal enum CaptureProbe { Default, Ui, Text, Scenes }

internal sealed record CaptureOptions(string Output, CaptureProbe Probe, string? Audio, Vector2I[] Sizes);

internal sealed record LaunchOptions(string Pack, string[] GameArgs, CaptureOptions? Capture)
{
    internal const string EmbeddedPack = "-";
    public const string Help = "Usage: netdot2d [PACK_DIR_OR_ARCHIVE] [-- GAME_ARGS]\nWithout a pack argument, looks for a manifest resource, an executable pack, then pack.ndpack or pack/ beside the application. For offline capture: netdot2d capture --help";
    public const string CaptureHelp = "Usage: netdot2d capture PACK_DIR_OR_ARCHIVE_OR_- OUTPUT [--probe ui|text|scenes] [--audio FILE] [--size WxH[,WxH]] [-- GAME_ARGS]";

    public static LaunchOptions Parse(string[] args, string? applicationDirectory,string? executable=null,bool hasEmbeddedPack=false)
    {
        int split = Array.IndexOf(args, "--");
        string[] gameArgs = split >= 0 ? args[(split + 1)..] : [];
        if (split >= 0) args = args[..split];
        if (args is [var pack] && !pack.StartsWith('-') && pack != "capture")
            return new(pack, gameArgs, null);
        if (args.Length == 0 && hasEmbeddedPack) return new(EmbeddedPack, gameArgs, null);
        if (args.Length == 0 && applicationDirectory is not null && FindBundledPack(applicationDirectory,executable) is { } bundledPack)
            return new(bundledPack, gameArgs, null);
        if (args is not ["capture", var directory, var output, ..])
            throw new ArgumentException(args is ["capture", ..] ? CaptureHelp : Help);
        if ((directory.StartsWith('-') && (directory != EmbeddedPack || !hasEmbeddedPack)) || output.StartsWith('-')) throw new ArgumentException(CaptureHelp);

        string? audio = null;
        CaptureProbe probe = CaptureProbe.Default;
        Vector2I[] sizes = [];
        for (int i = 3; i < args.Length; i++)
        {
            string option = args[i];
            if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith('-'))
                throw new ArgumentException($"Expected a value after {option}.");
            string value = args[++i];
            switch (option)
            {
                case "--audio" when audio is null: audio = value; break;
                case "--probe" when probe == CaptureProbe.Default:
                    probe = value switch
                    {
                        "ui" => CaptureProbe.Ui, "text" => CaptureProbe.Text, "scenes" => CaptureProbe.Scenes,
                        _ => throw new ArgumentException("Expected --probe ui, text or scenes.")
                    };
                    break;
                case "--size" when sizes.Length == 0: sizes = Array.ConvertAll(value.Split(','), ParseSize); break;
                default: throw new ArgumentException($"Unknown or duplicate capture option: {option}");
            }
        }
        if (sizes.Length > 0 && (audio is not null || probe != CaptureProbe.Default))
            throw new ArgumentException("--size cannot be combined with --probe or --audio.");
        return new(directory, gameArgs, new(output, probe, audio, sizes));
    }

    private static string? FindBundledPack(string applicationDirectory,string? executable)
    {
        if(PackArchive.HasExecutablePack(executable))return executable;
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
