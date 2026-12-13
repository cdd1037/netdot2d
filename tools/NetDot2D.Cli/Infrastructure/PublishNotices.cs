using NetDot2D.Pack;

namespace NetDot2D.Cli;

internal static class PublishNotices
{
    // The exporter names packed fonts by SHA-256 of their bytes.
    private static readonly (string Asset, string Notice, string Title)[] KnownFonts =
    [
        (PackBuiltInFonts.DefaultAsset, "OpenSans-OFL.txt", "Open Sans"),
        ("33fdf13829283fcbb355e4cb6541c843678fd98dd1cc7cef83625255ca526d1d.ttf", "NetDot2D-CJK-Test-OFL.txt", "NetDot2D sample CJK font")
    ];

    public static void Write(string output, string? nativeNotices, string? pack)
    {
        using var writer = File.CreateText(Path.Combine(output, PackArchive.NoticeFileName));
        Write(writer, nativeNotices, pack is null ? null : asset => File.Exists(Path.Combine(pack, "fonts", asset)));
    }

    public static void WriteArchive(string output, string nativeNotices, PackArchive archive)
    {
        using var writer = new StringWriter();
        // The full game runtime carries the default font even if the scene archive has no fonts.
        Write(writer, nativeNotices, asset => asset == PackBuiltInFonts.DefaultAsset || archive.TryGet("fonts/" + asset, out _));
        string contents = writer.ToString();
        if (!File.Exists(output) || File.ReadAllText(output) != contents)
            File.WriteAllText(output, contents);
    }

    private static void Write(TextWriter writer, string? nativeNotices, Func<string, bool>? hasFont)
    {
        writer.WriteLine("NetDot2D distribution: third-party notices");
        writer.WriteLine("Add notices for any other components and assets distributed by your project.");
        if (nativeNotices is not null)
        {
            if (!Directory.Exists(nativeNotices))
                throw new ToolException("The native bridge did not provide third-party notices.");
            foreach (var file in Directory.EnumerateFiles(nativeNotices, "*.txt").Order(StringComparer.Ordinal))
                WriteSection(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file));
        }
        if (hasFont is null) return;
        foreach (var (asset, notice, title) in KnownFonts)
        {
            if (!hasFont(asset)) continue;
            using var data = typeof(PublishNotices).Assembly.GetManifestResourceStream("NetDot2D.Authoring.Notices." + notice)
                ?? throw new InvalidDataException($"Missing bundled notice {notice}.");
            using var reader = new StreamReader(data);
            WriteSection(title, reader.ReadToEnd());
        }

        void WriteSection(string name, string contents)
        {
            writer.WriteLine();
            writer.WriteLine($"===== {name} =====");
            writer.WriteLine();
            writer.WriteLine(contents);
        }
    }
}
