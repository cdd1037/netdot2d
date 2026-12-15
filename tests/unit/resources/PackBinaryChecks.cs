using NetDot2D.Pack;

internal static partial class UnitChecks
{
    private static void PackBinaryCodec()
    {
        var min = new ScenePack(ScenePack.CurrentVersion, 320, 180, []);
        byte[] minimal = Encode(min, PackBinary.WriteScene);
        Check(minimal.Length == 10 && minimal[3] == ScenePack.CurrentVersion, "scene header follows model version");
        Reject(() => PackBinary.ReadScene(new MemoryStream([.. minimal.AsSpan(0, 3), 9, .. minimal.AsSpan(4)])),
            "obsolete scene header");
        ScenePack defaults = PackBinary.ReadScene(new MemoryStream(minimal));
        Check(defaults is { PhysicsHz: 60, TooltipDelay: .5, EmbedSubwindows: true, Nodes.Length: 0, Actions: null, Scenes: null },
            "scene default and absent values");

        foreach (var aspect in Enum.GetValues<CanvasAspect>())
        {
            var canvas = min with { Canvas = new(aspect) };
            Check(PackBinary.ReadScene(new MemoryStream(Encode(canvas, PackBinary.WriteScene))).Canvas == canvas.Canvas,
                $"scene canvas aspect round trip: {aspect}");
        }

        var stretch = min with { Canvas = new(CanvasAspect.KeepWidth, true, 2.5f) };
        Check(PackBinary.ReadScene(new MemoryStream(Encode(stretch, PackBinary.WriteScene))).Canvas == stretch.Canvas,
            "canvas aspect survives with independent integer scaling and project factor");

        var track = new ValueTrackRecord("根", "position", true, true, [new(.5, -2, 3, Ease: .75f)], Kind: 2);
        var clip = new TrackClipRecord("walk", 1, 0, [track]);
        var node = new NodeRecord(-1, "根", "Control", null, 0, 0, 320, 180, 0, null, true,
            new(StringComparer.Ordinal) { ["empty"] = new(ExportFieldKind.String, Text: ""), ["null"] = new(ExportFieldKind.String) },
            Material: new("res://x.gdshader", new() { ["opacity"] = .5f }, VectorParams: new() { ["tint"] = [1, 0, 1, 1] }),
            AnimationPlayer: new("根", "walk", 1, 0, [clip], [new("file", "res://x.tres", null), new("inline", null, new([clip]))]),
            Owner: int.MinValue, Z: int.MaxValue, SpriteOffsetX: BitConverter.Int32BitsToSingle(int.MinValue),
            ViewportTexture: 0, BackBuffer: new(1, 2, 3, 4, 5), Groups: ["actors", "值"], YSort: true,
            Label: new("fit", "font", 16, 3, 2, 0, 0, [1, 1, 1, 1], FontFit: new(true, 12, 36)),
            Ui: new([0, 0, 0, 0], [0, 0, 100, 40], 0, 0, 1, 1, 1, 0, 4, true, 0,
                new(RichText: new("[font_size=24]fit[/font_size]", true, false, false, false, 3, false, -1, 0, FontFit: new(false, 15, 60)))));
        var pack = min with
        {
            Nodes = [node],
            EmbedSubwindows = false,
            FullscreenShortcutEnabled = false,
            ClearColor = [.13f, .15f, .13f, 1],
            BootColor = [.2f, .4f, .6f, 1],
            ApplicationName = "瓦岗：窗口 / 标题",
            WindowWidth = 800,
            WindowHeight = 600,
            WindowResizable = false,
            Actions = [],
            Scenes = new() { ["z"] = [node], ["a"] = [] },
            ProjectTheme = new(null, null, 18, [new("Control", "panel", "style", Style: new("Flat", [1, 2, 3, 4], Center: false, AntiAliasing: false, AntiAliasingSize: .5f, CornerDetail: 3))]),
            UserData = "",
        };
        byte[] scene = Encode(pack, PackBinary.WriteScene);
        var copy = PackBinary.ReadScene(new MemoryStream(scene));
        var c = copy.Nodes.Single();
        Check(copy is { Version: ScenePack.CurrentVersion, UserData: "", EntryScene: null, Actions.Length: 0, EmbedSubwindows: false, FullscreenShortcutEnabled: false }
            && copy.ClearColor!.SequenceEqual(pack.ClearColor!)
            && copy.BootColor!.SequenceEqual(pack.BootColor!)
            && copy.ApplicationName == pack.ApplicationName && copy.WindowWidth == 800 && copy.WindowHeight == 600 && !copy.WindowResizable
            && copy.Scenes!["a"].Length == 0 && copy.Scenes["z"].Single().Name == "根"
            && copy.ProjectTheme!.Items.Single().Style is { Center: false, Margins.Length: 4, AntiAliasing: false, AntiAliasingSize: .5f, CornerDetail: 3 }, "binary scene shape");
        Check(c is { Name: "根", Script: null, Owner: int.MinValue, Z: int.MaxValue, ViewportTexture: 0, BackBuffer.Height: 5 }
            && BitConverter.SingleToInt32Bits(c.SpriteOffsetX) == int.MinValue
            && c.YSort && c.Groups!.SequenceEqual(["actors", "值"])
            && c.Fields["empty"].Text == "" && c.Fields["null"].Text is null
            && c.Material!.VectorParams!["tint"].SequenceEqual([1f, 0f, 1f, 1f])
            && c.AnimationPlayer!.Libraries![0] is { Inline: null, Path: "res://x.tres" }
            && c.AnimationPlayer.Libraries[1].Inline!.Clips[0].Tracks[0].Keys[0].Ease == .75f, "binary node and nested values");
        Check(c.Label?.FontFit is { Enabled: true, Minimum: 12, Maximum: 36 } &&
            c.Ui?.Common?.RichText?.FontFit is { Enabled: false, Minimum: 15, Maximum: 60 }, "fitted text preserves enabled and dormant settings");
        Check(scene.SequenceEqual(Encode(copy, PackBinary.WriteScene)), "binary scene canonical round trip");
        Check(scene.SequenceEqual(Encode(pack with { Scenes = new() { ["a"] = [], ["z"] = [node] } }, PackBinary.WriteScene)),
            "pack dictionaries are ordered ordinally independent of their insertion order");

        var shader = new ShaderDescriptor(1, ["alpha"], [.4f], VectorNames: [], VectorKinds: null,
            SamplerNames: ["texture"], SamplerLinear: [false], CanvasBuiltins: true, ScreenSampler: 0, ScreenMipmaps: true);
        byte[] shaderBytes = Encode(shader, PackBinary.WriteShader);
        ShaderDescriptor s = PackBinary.ReadShader(new MemoryStream(shaderBytes));
        Check(PackBinary.HasShaderHeader(shaderBytes) && !PackBinary.HasShaderHeader(scene) && !PackBinary.HasShaderHeader(shaderBytes.AsSpan(0, 3))
            && s is { Blend: 1, VectorNames.Length: 0, VectorKinds: null, ScreenSampler: 0, ScreenMipmaps: true, CanvasBuiltins: true }
            && s.Names.SequenceEqual(shader.Names) && s.Defaults.SequenceEqual(shader.Defaults)
            && s.SamplerLinear!.SequenceEqual([false]), "binary shader layout, defaults and header");

        var shortStrings = new ShaderDescriptor(0, ["", "根", "根"], []);
        byte[] v8Strings = [0x48, 0x4e, 0x44, 8, 0, 0, 3, 2, 8, 0xe6, 0xa0, 0xb9, 3, 0];
        Check(v8Strings.SequenceEqual(Encode(shortStrings, PackBinary.WriteShader)) &&
            PackBinary.ReadShader(new MemoryStream(v8Strings)).Names.SequenceEqual(shortStrings.Names),
            "v8 string bytes, including empty, multi-byte and backreference records");

        string longName = new('根', 86); // 258 UTF-8 bytes; exercises the heap fallback.
        var edgeStrings = new ShaderDescriptor(0, [new string('a', 256), longName, longName], []);
        byte[] edgeBytes = Encode(edgeStrings, PackBinary.WriteShader);
        var decodedStrings = PackBinary.ReadShader(new MemoryStream(edgeBytes)).Names;
        Check(decodedStrings.SequenceEqual(edgeStrings.Names) && ReferenceEquals(decodedStrings[1], decodedStrings[2]),
            "v8 strings at both sides of the stack buffer boundary");

        for (int i = 0; i < scene.Length; i++)
            Reject(() => PackBinary.ReadScene(new MemoryStream(scene, 0, i)), "truncated scene");
        Reject(() => PackBinary.ReadShader(new MemoryStream(scene)), "wrong pack type");
        Reject(() => PackBinary.ReadShader(new MemoryStream([.. shaderBytes, 0])), "trailing data");
        Reject(() => PackBinary.ReadScene(new MemoryStream([.. minimal.AsSpan(0, 4), 0, 0, 0, 0xff, 0xff, 0x7f])), "oversized node array");
        Reject(() => PackBinary.ReadScene(new MemoryStream([.. minimal.AsSpan(0, 4), 0x80, 0x80, 0x80, 0x04])), "unknown scene option");
        Reject(() => PackBinary.ReadScene(new MemoryStream([.. minimal.AsSpan(0, 4), 0x80, 0])), "overlong varint");
        Reject(() => PackBinary.ReadShader(new MemoryStream([.. shaderBytes.AsSpan(0, 4), 0, 0, 1, 1, 0])), "unbound string reference");
        Reject(() => PackBinary.ReadShader(new MemoryStream([.. shaderBytes.AsSpan(0, 4), 0, 0, 1, 4, 0xff, 0])), "corrupt UTF-8");
        Reject(() => Encode(min with { Version = 8 }, PackBinary.WriteScene), "reject old scene pack version");
        Console.WriteLine($"PASS v{ScenePack.CurrentVersion} scene/v8 shader binary codec round trip, deterministic maps and malformed input");
    }

    private static byte[] Encode<T>(T value, Action<Stream, T> write)
    {
        using var stream = new MemoryStream();
        write(stream, value);
        return stream.ToArray();
    }

    private static void Reject(Action action, string caseName)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException($"Expected binary pack rejection: {caseName}");
    }
}
