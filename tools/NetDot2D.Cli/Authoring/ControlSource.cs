using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private UiRecord ReadControl(AuthoredNode node, NodeProperties p, string? texture, float rotation,
        float[] scale, bool visible, out LabelRecord? label)
    {
        string kind = node.Kind;
        string location = $"{node.At} ({node.Name})";
        label = null;
        TextFitRecord? ReadTextFit()
        {
            var fit = new TextFitRecord(p.Bool("resize_font_to_fit"), p.Int("minimum_font_size", 10), p.Int("maximum_font_size", 60));
            return fit is { Enabled: false, Minimum: 10, Maximum: 60 } ? null : fit;
        }
        _ = p.Int("layout_mode"); _ = p.Int("anchors_preset"); // Editor hints; effective anchors and offsets are serialized below.
        float[] anchors = [p.Float("anchor_left"), p.Float("anchor_top"), p.Float("anchor_right"), p.Float("anchor_bottom")];
        float[] offsets = [p.Float("offset_left"), p.Float("offset_top"), p.Float("offset_right"), p.Float("offset_bottom")];
        float[] minimum = p.Vector("custom_minimum_size"), pivot = p.Vector("pivot_offset");
        bool asButton = kind is "Button" or "CheckBox" or "CheckButton";
        int focus = p.Int("focus_mode", kind switch
        {
            "SubViewportContainer" => 1,
            "RichTextLabel" => 3,
            "Button" or "CheckBox" or "CheckButton" or "OptionButton" or "TextureButton" or
                "LineEdit" or "Tree" or "HSlider" or "VSlider" => 2,
            _ => 0
        }, 0, 3);
        ThemeRecord? theme = null;
        if (p.Pop("theme") is { Value.Data: not null } themeRef)
        {
            var (resource, document) = Resource(themeRef, "Theme");
            theme = ReadTheme(resource, document);
        }
        var themeType = p.Text("theme_type_variation");
        var overrides = ReadThemeOverrides(p.Remaining);
        var common = new CommonUiRecord(Theme: theme, Overrides: overrides.Length == 0 ? null : overrides);
        common = ReadWidget(node, p, common, overrides);
        if (kind == "SpinBox")
        {
            common = common with
            {
                Range = ReadRange(p, 1),
                Spin = new(p.Text("format"), p.Text("plural_format"), p.Bool("editable", true), p.Bool("select_all_on_focus"),
                    p.Bool("update_on_text_changed"), p.Number("custom_arrow_step"), p.Int("alignment"), p.Int("format_auto_translate_mode", 2))
            };
        }
        if (kind is "MarginContainer" or "GridContainer" or "CenterContainer")
            common = common with
            {
                Container = new(TopLeft: kind == "CenterContainer" && p.Bool("use_top_left"),
                Columns: kind == "GridContainer" ? p.Int("columns", 1) : 1)
            };
        if (kind == "ScrollContainer")
            common = common with
            {
                Scroll = new(p.Int("scroll_horizontal"), p.Int("scroll_vertical"),
                p.Int("horizontal_scroll_mode", 1), p.Int("vertical_scroll_mode", 1), p.Bool("follow_focus"), p.Bool("scroll_horizontal_by_default"),
                ScrollContainer.DefaultScrollbarThickness, ScrollContainer.DefaultScrollbarThickness, 0, 0,
                p.Float("scroll_horizontal_custom_step", -1), p.Float("scroll_vertical_custom_step", -1), p.Bool("draw_focus_border"))
            };
        if (kind == "ColorRect")
            common = common with { Color = Color(p.Read("color")) };
        if (kind == "TextureRect")
            common = common with { Image = new(texture, p.Int("expand_mode"), p.Int("stretch_mode"), p.Bool("flip_h"), p.Bool("flip_v")) };
        if (asButton || kind == "Label")
        {
            string text = p.Text("text");
            int alignment = asButton ? p.Int("alignment", kind == "Button" ? 1 : 0) : p.Int("horizontal_alignment");
            var caption = Caption(kind, overrides, text, alignment);
            if (kind == "Label")
            {
                label = caption with
                {
                    Wrap = p.Int("autowrap_mode"),
                    Vertical = p.Int("vertical_alignment"),
                    ClipText = p.Bool("clip_text"),
                    Overrun = p.Int("text_overrun_behavior"),
                    MaxLines = p.Int("max_lines_visible", -1),
                    FontFit = ReadTextFit(),
                    Settings = p.Pop("label_settings") is { Value.Data: not null } settings ? ReadLabelSettings(settings) : null
                };
            }
            else common = common with { Button = ReadButton(p, text, alignment, kind != "Button", false), Caption = caption };
        }
        if (kind == "RichTextLabel")
        {
            var font = overrides.FirstOrDefault(item => item is { Kind: "font", Name: "normal_font" });
            var size = overrides.FirstOrDefault(item => item is { Kind: "size", Name: "normal_font_size" });
            var color = overrides.FirstOrDefault(item => item is { Kind: "color", Name: "default_color" })?.Color ?? [1, 1, 1, 1];
            bool selection = p.Bool("selection_enabled");
            if (selection && !node.Properties.ContainsKey("focus_mode")) focus = 2;
            common = common with
            {
                RichText = new(p.Text("text"), p.Bool("bbcode_enabled"), p.Bool("fit_content"), p.Bool("scroll_active", true), p.Bool("scroll_following"),
                    p.Int("autowrap_mode", 3), selection, p.Int("visible_characters", -1), p.Int("visible_characters_behavior"), p.Int("horizontal_alignment"), ReadTextFit()),
                Caption = new("", font?.Asset ?? _font?.Asset ?? DefaultFont(), size is { Number: > 0 } ? size.Number : 16,
                    0, 0, 0, 0, color, font?.Path ?? _font?.ResourcePath)
            };
        }
        VideoRecord? video = null;
        if (kind == "VideoStreamPlayer")
        {
            var stream = p.Pop("stream");
            string? path = stream is { Value.Data: not null } ? VideoReference(stream) : null;
            if (p.Int("audio_track") != 0) throw new InvalidDataException($"{location}: only the first video audio track is supported");
            string bus = p.Text("bus", "Master");
            if (!VideoBuses().Any(item => item.Name == bus))
                throw new InvalidDataException($"{location}: video audio bus is not defined: {bus}");
            float speed = p.Float("speed_scale", 1);
            if (!float.IsFinite(speed) || speed < 0) throw new InvalidDataException($"{location}: video speed must be finite and nonnegative");
            int buffering = p.Int("buffering_msec", 500);
            if (buffering is < 1 or > 2000) throw new InvalidDataException($"{location}: video buffering must be 1–2000 ms");
            video = new(path, p.Bool("autoplay"), p.Bool("loop"), p.Bool("paused"), p.Bool("expand"), p.Float("volume_db"), bus, buffering, speed);
        }
        string[] neighbors = [Neighbor("left"), Neighbor("top"), Neighbor("right"), Neighbor("bottom")];
        string Neighbor(string side) => p.Read("focus_neighbor_" + side)?.AsCall("NodePath", 1).Args[0].Text() ?? "";
        int mouse = kind switch
        {
            "Label" => 2,
            "TextureRect" or "HBoxContainer" or "VBoxContainer" or "GridContainer" or "CenterContainer" or
                "MarginContainer" or "ScrollContainer" or "SubViewportContainer" or "HFlowContainer" or "TabContainer" => 1,
            _ => 0
        };
        int vertical = kind switch { "Label" => 4, "HSlider" or "ProgressBar" => 0, _ => 1 };
        bool box = kind is "HBoxContainer" or "VBoxContainer";
        return new(anchors, offsets, minimum[0], minimum[1],
            p.Int("size_flags_horizontal", kind == "VSlider" ? 0 : 1), p.Int("size_flags_vertical", vertical),
            p.Float("size_flags_stretch_ratio", 1), focus, 4, visible,
            p.Int("mouse_filter", mouse, 0, 2), common, p.Bool("clip_contents", kind is "Tree" or "ScrollContainer" or "RichTextLabel"),
            p.Bool("mouse_force_pass_scroll_events", true), p.Int("grow_horizontal", 1), p.Int("grow_vertical", 1),
            box ? p.Int("alignment") : 0, rotation, scale[0], scale[1], pivot[0], pivot[1],
            ThemeType: themeType, Tooltip: p.Text("tooltip_text"), Cursor: p.Int("mouse_default_cursor_shape", kind == "LineEdit" ? 1 : 0),
            ClipChildren: p.Int("clip_children"), Video: video, BoxReverseSort: box && p.Bool("reverse_sort"),
            FocusNeighbors: neighbors.Any(path => path.Length != 0) ? neighbors : null);
    }

    // Even initially empty controls need a font for text assigned by a script later.
    private LabelRecord Caption(string kind, ThemeItem[] overrides, string text, int alignment)
    {
        var font = overrides.FirstOrDefault(item => item is { Kind: "font", Name: "font" });
        var size = overrides.FirstOrDefault(item => item is { Kind: "size", Name: "font_size" });
        var spacing = overrides.FirstOrDefault(item => item is { Kind: "constant", Name: "line_spacing" });
        // Match the Godot 4.8 theme when no authored color overrides it.
        float intensity = kind switch { "Label" => 1f, "Tree" => .7f, "ProgressBar" => .95f, _ => .875f };
        var color = overrides.FirstOrDefault(item => item is { Kind: "color", Name: "font_color" })?.Color
            ?? [intensity, intensity, intensity, 1];
        return new(text, font?.Asset ?? _font?.Asset ?? DefaultFont(), size is { Number: > 0 } ? size.Number : 16,
            spacing?.Number ?? (kind == "Label" ? 3 : 0), 0, alignment, kind == "Label" ? 0 : 1, color,
            font?.Path ?? _font?.ResourcePath, ProjectDefault: font is null);
    }
}
