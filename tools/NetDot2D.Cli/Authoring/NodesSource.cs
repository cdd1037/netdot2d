using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private NodeRecord[] PackScene(string path)
    {
        var root = ReadScene(path);
        var result = new List<NodeRecord>();
        var ids = new Dictionary<AuthoredNode, int>();
        var viewportTextures = new List<(int Consumer, AuthoredNode Source)>();
        Visit(root, -1, false);
        foreach (var (consumer, source) in viewportTextures)
        {
            int target = ids[source];
            if (result[target].OffscreenViewport is { Transparent: true } && result[consumer].Material is not null)
                throw new InvalidDataException($"{source.At}: transparent ViewportTexture requires the default canvas material on {result[consumer].Name}");
            result[consumer] = result[consumer] with { ViewportTexture = target };
        }
        foreach (var (node, index) in ids)
            if (node.Connections is { Count: > 0 } connections)
                result[index] = result[index] with { Connections = BakeConnections(connections, ids, result) };
        return result.ToArray();
        void Visit(AuthoredNode node, int parent, bool insideViewport)
        {
            int index = result.Count;
            ids.Add(node, index);
            int owner = node.Owner is null ? -1 : ids.GetValueOrDefault(node.Owner, -1);
            if (insideViewport && node.Kind == "SubViewport")
                throw new InvalidDataException($"{node.At}: nested SubViewport rendering is not supported");
            var record = BakeNode(node, parent, owner, out var source);
            if (source is not null)
            {
                if (insideViewport)
                    throw new InvalidDataException($"{node.At}: sampling a ViewportTexture inside a SubViewport is not supported (including self-references and cycles)");
                viewportTextures.Add((index, source));
            }
            result.Add(record);
            insideViewport |= node.Kind == "SubViewport";
            foreach (var child in node.Children) Visit(child, index, insideViewport);
        }
    }

    private NodeRecord BakeNode(AuthoredNode node, int parent, int owner, out AuthoredNode? viewportSource)
    {
        string kind = node.Kind;
        string location = $"{node.At} ({node.Name})";
        bool asNode = PackNodeProfileSource.IsNode2D(kind);
        bool asUi = PackNodeProfileSource.IsControl(kind);
        if (!asNode && !asUi && !PackNodeProfileSource.IsOtherSourceNode(kind))
            throw new InvalidDataException($"{location}: unsupported node type {kind}");
        var p = new NodeProperties(node);
        var properties = p.Remaining;
        int process = p.Int("process_mode");
        bool unique = p.Bool("unique_name_in_owner");
        int layer = kind == "CanvasLayer" ? p.Int("layer", 1) : 0;
        float[] position = asNode ? p.Vector("position") : [0, 0];
        float[] scale = asNode || asUi ? p.Vector("scale", 1, 1) : [1, 1];
        float rotation = asNode || asUi ? p.Float("rotation") : 0;
        float skew = asNode ? p.Float("skew") : 0;
        bool visible = asNode || asUi ? p.Bool("visible", true) : true;
        int z = asNode || asUi ? p.Int("z_index") : 0;
        bool zRelative = asNode || asUi ? p.Bool("z_as_relative", true) : true;
        int filter = asNode || asUi ? p.Int("texture_filter") : 0, repeat = asNode || asUi ? p.Int("texture_repeat") : 0;
        bool ySort = (asNode || asUi) && kind != "TileMapLayer" && p.Bool("y_sort_enabled");
        bool behind = asNode || asUi ? p.Bool("show_behind_parent") : false;
        var material = kind is "Sprite2D" or "TextureRect" or "ColorRect" && p.Pop("material") is { } mat && mat.Value.Data is not null
            ? Material(mat) : null;
        string? texture = ReadCanvasTexture(kind is "Sprite2D" or "TextureRect" ? p.Pop("texture") : null, out viewportSource);
        bool centered = kind == "Sprite2D" && p.Bool("centered", true);
        int hframes = kind == "Sprite2D" ? p.Int("hframes", 1) : 1, vframes = kind == "Sprite2D" ? p.Int("vframes", 1) : 1;
        int frame = kind == "Sprite2D" ? p.Int("frame") : 0;
        float[] spriteOffset = kind == "Sprite2D" ? p.Vector("offset") : [0, 0];
        TimerRecord? timer = kind == "Timer"
            ? new(p.Float("wait_time", 1), p.Int("process_callback", 1), p.Bool("one_shot"), p.Bool("autostart"), p.Bool("ignore_time_scale")) : null;
        ShapeRecord? shape = null;
        if (kind is "Line2D" or "Polygon2D")
        {
            bool line = kind == "Line2D";
            bool closed = line && p.Bool("closed");
            var raw = p.Read(line ? "points" : "polygon");
            float[] points = [];
            if (raw is { } value)
            {
                if (value.Data is not Call { Name: "PackedVector2Array" } pointsCall || pointsCall.Args.Length % 2 != 0 ||
                    pointsCall.Args.Length > (closed ? 8190 : 8192))
                    throw value.Error("expected a bounded PackedVector2Array");
                points = pointsCall.Args.Select(v => v.Float()).ToArray();
                if (Array.Exists(points, v => !float.IsFinite(v))) throw value.Error("shape point must be finite");
            }
            var offset = line ? [0f, 0f] : p.Vector("offset");
            float strokeWidth = line ? p.Float("width", 10) : 0;
            if (!float.IsFinite(strokeWidth) || strokeWidth < 0) throw new InvalidDataException($"{location}: invalid line width");
            shape = new(points, Color(p.Read(line ? "default_color" : "color")), strokeWidth, closed, line && p.Bool("antialiased"), offset[0], offset[1]);
        }
        BackBufferRecord? buffer = null;
        if (kind == "BackBufferCopy")
        {
            var rect = p.Read("rect") is { } raw ? raw.AsCall("Rect2", 4).Args.Select(v => v.Float()).ToArray() : [-100, -100, 200, 200];
            buffer = new(p.Int("copy_mode", 1), rect[0], rect[1], rect[2], rect[3]);
        }
        TileMapRecord? tiles = null;
        if (kind == "TileMapLayer")
        {
            if (p.Bool("y_sort_enabled") || p.Int("y_sort_origin") != 0 || p.Bool("x_draw_order_reversed"))
                throw new InvalidDataException($"{location}: per-cell TileMapLayer sorting is not supported");
            _ = p.Int("rendering_quadrant_size", 16); // The renderer always uses 16×16 chunks.
            _ = p.Bool("collision_enabled"); _ = p.Bool("navigation_enabled"); _ = p.Bool("occlusion_enabled");
            tiles = ReadTileMap(p.Pop("tile_set"), p.Read("tile_map_data"), p.Bool("enabled", true), visible);
        }
        CameraRecord? camera = null;
        if (kind == "Camera2D")
        {
            var zoom = p.Vector("zoom", 1, 1); var offset = p.Vector("offset");
            camera = new(p.Bool("enabled", true), zoom[0], zoom[1], offset[0], offset[1], p.Int("anchor_mode", 1), p.Bool("ignore_rotation", true),
                p.Bool("limit_enabled", true), p.Int("limit_left", -10_000_000), p.Int("limit_top", -10_000_000),
                p.Int("limit_right", 10_000_000), p.Int("limit_bottom", 10_000_000), p.Bool("limit_smoothed"),
                p.Bool("position_smoothing_enabled"), p.Float("position_smoothing_speed", 5), p.Int("process_callback", 1),
                p.Bool("rotation_smoothing_enabled"), p.Float("rotation_smoothing_speed", 5), p.Bool("drag_horizontal_enabled"), p.Bool("drag_vertical_enabled"),
                p.Float("drag_horizontal_offset"), p.Float("drag_vertical_offset"), p.Float("drag_left_margin", .2f), p.Float("drag_top_margin", .2f),
                p.Float("drag_right_margin", .2f), p.Float("drag_bottom_margin", .2f));
        }

        LabelRecord? label = null;
        var ui = asUi ? ReadControl(node, p, texture, rotation, scale, visible, out label) : null;
        float width = ui is null ? 0 : Math.Max(0, ui.Offsets[2] - ui.Offsets[0]);
        float height = ui is null ? 0 : Math.Max(0, ui.Offsets[3] - ui.Offsets[1]);
        var pathData = kind switch
        {
            "Path2D" => ReadPathCurve(p.Pop("curve")),
            "PathFollow2D" => new PathRecord(Progress: p.Float("progress"), HOffset: p.Float("h_offset"), VOffset: p.Float("v_offset"),
                Rotates: p.Bool("rotates", true), Cubic: p.Bool("cubic_interp", true), Loop: p.Bool("loop", true),
                ProgressRatio: p.Read("progress_ratio")?.Float()),
            _ => null
        };
        var animation = kind == "AnimatedSprite2D" ? ReadSpriteAnimation(properties, visible) : null;
        var player = kind == "AnimationPlayer" ? ReadAnimationPlayer(properties) : null;
        FileDialogRecord? dialog = kind == "FileDialog" ? new(p.Text("title"), p.Int("file_mode", 4), p.Int("access"),
            p.Bool("use_native_dialog"), p.Read("filters") is { } filters
                ? filters.Data is Call { Name: "PackedStringArray" } strings
                    ? strings.Args.Select(item => item.Text()).ToArray()
                    : throw filters.Error("expected PackedStringArray filters")
                : []) : null;
        AudioRecord? audio = kind == "AudioStreamPlayer" ? Audio(p.Pop("stream"), p.Float("volume_db"), p.Text("bus", "Master")) : null;
        ParallaxRecord? parallax = null;
        if (kind == "Parallax2D")
        {
            var scrollScale = p.Vector("scroll_scale", 1, 1); var offset = p.Vector("scroll_offset"); var period = p.Vector("repeat_size");
            parallax = new(scrollScale[0], scrollScale[1], offset[0], offset[1], period[0], period[1], p.Int("repeat_times", 1));
        }
        SubViewportRecord? viewport = kind == "SubViewport"
            ? ReadSubViewport(p.Read("size"), p.Bool("transparent_bg"), p.Int("render_target_update_mode", 2), p.Bool("gui_disable_input"), location) : null;
        if (viewport is not null) _ = p.Bool("disable_3d");
        SubViewportContainerRecord? display = kind == "SubViewportContainer"
            ? ReadViewportDisplay(node, p.Bool("stretch"), p.Int("stretch_shrink", 1), location) : null;
        var script = p.Pop("script");
        var fields = new Dictionary<string, ExportField>(StringComparer.Ordinal);
        string? scriptName = script is not null && script.Value.Data is not null ? BindScript(External(script), properties, fields) : null;
        if (properties.FirstOrDefault() is { Key: not null } unexpected)
            throw unexpected.Value.Value.Error($"{location}: unsupported property {unexpected.Key}");

        return new(parent, node.Name, kind, scriptName, position[0], position[1], width, height, layer, kind == "Sprite2D" ? texture : null, centered, fields, material,
            audio, ui, label, asNode ? new(rotation, scale[0], scale[1], skew) : null, camera, Tiles: tiles, Timer: timer, Animation: animation, AnimationPlayer: player, ProcessMode: process, Owner: owner,
            Unique: unique, Z: z, TextureFilter: filter, BehindParent: behind, ZRelative: zRelative, Hframes: hframes, Vframes: vframes, Frame: frame,
            FileDialog: dialog, TextureRepeat: repeat, SpriteOffsetX: spriteOffset[0], SpriteOffsetY: spriteOffset[1], Node2DVisible: visible, BackBuffer: buffer,
            OffscreenViewport: viewport, ViewportDisplay: display,
            Groups: node.Groups.Count == 0 ? null : node.Groups.Order(StringComparer.Ordinal).ToArray(),
            YSort: ySort, Shape: shape, Path: pathData, Parallax: parallax);
    }

    private static float[] Color(Value? raw) => raw?.AsCall("Color", 4).Args.Select(v => v.Float()).ToArray() ?? [1, 1, 1, 1];

    private AudioRecord Audio(AuthoredValue? stream, float volume, string bus)
    {
        if (bus != "Master")
            throw new InvalidDataException($"Source export currently supports only the Master audio bus: {bus}");
        if (stream is null || stream.Value.Data is null) return new(null, null, 0, 0, false, 0, 0, 0, volume, bus);
        string path = External(stream);
        var file = FilePath(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var settings = HasImport(file)
            ? GodotText.Read(FilePath(path + ".import"), path + ".import").FirstOrDefault(s => s.Kind == "params")?.Properties : null;
        if (ext is ".ogg" or ".mp3")
        {
            using AudioStream decoded = ext == ".ogg" ? AudioStreamOggVorbis.LoadFromFile(file) : AudioStreamMP3.LoadFromFile(file);
            bool loop = settings?.GetValueOrDefault("loop")?.Bool() ?? false;
            double offset = settings?.GetValueOrDefault("loop_offset")?.Number() ?? 0;
            return new(Store("audio", ext, decoded.GetRuntimePayload()!), ext[1..], 0, 0, loop, 0, 0, offset, volume, bus);
        }
        if (ext != ".wav")
            throw stream.Value.Error($"unsupported audio source {path}; expected PCM8/PCM16 WAV, Ogg Vorbis or MP3");
        var options = new Godot.Collections.Dictionary();
        foreach (var key in new[] { "edit/loop_mode", "edit/loop_begin", "edit/loop_end" })
            if (settings?.GetValueOrDefault(key) is { } option && option.Int() != -1)
                options[key] = option.Int();
        if (settings?.GetValueOrDefault("force/mono")?.Bool() == true ||
            settings?.GetValueOrDefault("force/8_bit")?.Bool() == true ||
            settings?.GetValueOrDefault("force/max_rate")?.Bool() == true ||
            settings?.GetValueOrDefault("edit/trim")?.Bool() == true ||
            settings?.GetValueOrDefault("edit/normalize")?.Bool() == true)
            throw stream.Value.Error($"WAV import processing is not supported: {path}");
        using var wav = AudioStreamWav.LoadFromFile(file, options);
        return new(Store("audio", ".pcm16", wav.GetRuntimePayload()!), "pcm16", wav.SampleRate, wav.Channels,
            wav.Loop, wav.LoopBegin, wav.LoopEnd, 0, volume, bus);
    }
}
