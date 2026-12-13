using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private NodeRecord[] PackScene(string path)
    {
        var root = ReadScene(path);
        var result = new List<NodeRecord>();
        var ids = new Dictionary<AuthoredNode,int>();
        var viewportTextures = new List<(int Consumer, AuthoredNode Source)>();
        Visit(root, -1, false);
        foreach (var (consumer, source) in viewportTextures)
        {
            int target = ids[source];
            if (result[target].OffscreenViewport is { Transparent:true } && result[consumer].Material is not null)
                throw new InvalidDataException($"{source.At}: transparent ViewportTexture requires the default canvas material on {result[consumer].Name}");
            result[consumer] = result[consumer] with { ViewportTexture = target };
        }
        foreach (var (node,index) in ids)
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
        bool asNode = kind is "Node2D" or "Sprite2D" or "Camera2D" or "BackBufferCopy" or "Line2D" or "Polygon2D" or "AnimatedSprite2D" or "Parallax2D" or "Path2D" or "PathFollow2D" or "TileMapLayer";
        bool asUi = kind is "Control" or "Label" or "RichTextLabel" or "Button" or "CheckBox" or "ColorRect" or "TextureRect" or
            "HBoxContainer" or "VBoxContainer" or "SpinBox" or "Panel" or "PanelContainer" or "VideoStreamPlayer" or "MarginContainer" or "GridContainer" or "CenterContainer" or "ScrollContainer" or "SubViewportContainer";
        if (!asNode && !asUi && kind is not ("Node" or "CanvasLayer" or "Timer" or "AudioStreamPlayer" or "FileDialog" or "SubViewport" or "AnimationPlayer"))
            throw new InvalidDataException($"{location}: unsupported node type {kind}");
        var properties = new Dictionary<string,AuthoredValue>(node.Properties, StringComparer.Ordinal);
        AuthoredValue? Pop(string key) => properties.Remove(key, out var raw) ? raw : null;
        Value? Get(string key) => Pop(key)?.Value;
        float F(string key, float fallback = 0) => Get(key)?.Float() ?? fallback;
        int I(string key, int fallback = 0) => Get(key)?.Int() ?? fallback;
        bool B(string key, bool fallback = false) => Get(key)?.Bool() ?? fallback;
        string S(string key, string fallback = "") => Get(key)?.Text() ?? fallback;
        float[] V(string key, float x = 0, float y = 0) =>
            Get(key) is { } raw ? raw.AsCall("Vector2", 2).Args.Select(v => v.Float()).ToArray() : [x,y];
        int process = I("process_mode");
        bool unique = B("unique_name_in_owner");
        int layer = kind == "CanvasLayer" ? I("layer",1) : 0;
        float[] position = asNode ? V("position") : [0,0];
        float[] scale = asNode || asUi ? V("scale", 1, 1) : [1,1];
        float rotation = asNode || asUi ? F("rotation") : 0;
        float skew = asNode ? F("skew") : 0;
        bool visible = asNode || asUi ? B("visible", true) : true;
        int z = asNode || asUi ? I("z_index") : 0;
        bool zRelative = asNode || asUi ? B("z_as_relative", true) : true;
        int filter = asNode || asUi ? I("texture_filter") : 0, repeat = asNode || asUi ? I("texture_repeat") : 0;
        bool ySort = (asNode || asUi) && kind != "TileMapLayer" && B("y_sort_enabled");
        bool behind = asNode || asUi ? B("show_behind_parent") : false;
        TextFitRecord? ReadTextFit()
        {
            var fit=new TextFitRecord(B("resize_font_to_fit"),I("minimum_font_size",10),I("maximum_font_size",60));
            return fit is {Enabled:false,Minimum:10,Maximum:60}?null:fit;
        }
        var material = kind is "Sprite2D" or "TextureRect" or "ColorRect" && Pop("material") is { } mat && mat.Value.Data is not null
            ? Material(mat) : null;
        string? texture = ReadCanvasTexture(kind is "Sprite2D" or "TextureRect" ? Pop("texture") : null, out viewportSource);
        bool centered = kind == "Sprite2D" && B("centered", true);
        int hframes = kind == "Sprite2D" ? I("hframes", 1) : 1, vframes = kind == "Sprite2D" ? I("vframes", 1) : 1;
        int frame = kind == "Sprite2D" ? I("frame") : 0;
        float[] spriteOffset = kind == "Sprite2D" ? V("offset") : [0,0];
        TimerRecord? timer = kind == "Timer"
            ? new(F("wait_time", 1), I("process_callback", 1), B("one_shot"), B("autostart"), B("ignore_time_scale")) : null;
        ShapeRecord? shape = null;
        if(kind is "Line2D" or "Polygon2D")
        {
            bool line=kind=="Line2D";
            bool closed=line&&B("closed");
            var raw=Get(line?"points":"polygon");
            float[] points=[];
            if(raw is {} value)
            {
                if(value.Data is not Call {Name:"PackedVector2Array"} pointsCall||pointsCall.Args.Length%2!=0||
                    pointsCall.Args.Length>(closed?8190:8192))
                    throw value.Error("expected a bounded PackedVector2Array");
                points=pointsCall.Args.Select(v=>v.Float()).ToArray();
                if(Array.Exists(points,v=>!float.IsFinite(v)))throw value.Error("shape point must be finite");
            }
            var offset=line?[0f,0f]:V("offset");
            float strokeWidth=line?F("width",10):0;
            if(!float.IsFinite(strokeWidth)||strokeWidth<0)throw new InvalidDataException($"{location}: invalid line width");
            shape=new(points,Color(Get(line?"default_color":"color")),strokeWidth,closed,line&&B("antialiased"),offset[0],offset[1]);
        }
        BackBufferRecord? buffer = null;
        if (kind == "BackBufferCopy")
        {
            var rect = Get("rect") is { } raw ? raw.AsCall("Rect2",4).Args.Select(v=>v.Float()).ToArray() : [-100,-100,200,200];
            buffer = new(I("copy_mode",1), rect[0], rect[1], rect[2], rect[3]);
        }
        TileMapRecord? tiles=null;
        if (kind=="TileMapLayer")
        {
            if(B("y_sort_enabled")||I("y_sort_origin")!=0||B("x_draw_order_reversed"))
                throw new InvalidDataException($"{location}: per-cell TileMapLayer sorting is not supported");
            _=I("rendering_quadrant_size",16); // The renderer always uses 16×16 chunks.
            _=B("collision_enabled");_=B("navigation_enabled");_=B("occlusion_enabled");
            tiles=ReadTileMap(Pop("tile_set"),Get("tile_map_data"),B("enabled",true),visible);
        }
        CameraRecord? camera = null;
        if (kind == "Camera2D")
        {
            var zoom = V("zoom", 1, 1); var offset = V("offset");
            camera = new(B("enabled",true),zoom[0],zoom[1],offset[0],offset[1],I("anchor_mode",1),B("ignore_rotation",true),
                B("limit_enabled", true), I("limit_left",-10_000_000), I("limit_top",-10_000_000),
                I("limit_right",10_000_000),I("limit_bottom",10_000_000),B("limit_smoothed"),
                B("position_smoothing_enabled"),F("position_smoothing_speed",5),I("process_callback",1),
                B("rotation_smoothing_enabled"),F("rotation_smoothing_speed",5),B("drag_horizontal_enabled"),B("drag_vertical_enabled"),
                F("drag_horizontal_offset"),F("drag_vertical_offset"),F("drag_left_margin",.2f),F("drag_top_margin",.2f),
                F("drag_right_margin",.2f),F("drag_bottom_margin",.2f));
        }

        UiRecord? ui = null;
        LabelRecord? label = null;
        float width = 0, height = 0;
        if (asUi)
        {
            _ = I("layout_mode"); _ = I("anchors_preset"); // Editor hints; effective anchors and offsets are serialized below.
            float[] anchors = [F("anchor_left"), F("anchor_top"), F("anchor_right"), F("anchor_bottom")];
            float[] offsets = [F("offset_left"), F("offset_top"), F("offset_right"), F("offset_bottom")];
            float[] minimum = V("custom_minimum_size"), pivot = V("pivot_offset");
            width = Math.Max(0, offsets[2]-offsets[0]); height = Math.Max(0, offsets[3]-offsets[1]);
            bool asButton = kind is "Button" or "CheckBox";
            int focus = I("focus_mode",asButton?2:kind=="SubViewportContainer"?1:0);
            ThemeRecord? theme = null;
            if (Pop("theme") is { Value.Data: not null } themeRef)
            {
                var (resource, document) = Resource(themeRef, "Theme");
                theme = ReadTheme(resource, document);
            }
            var themeType = S("theme_type_variation");
            var overrides = ReadThemeOverrides(properties);
            var common = new CommonUiRecord(Theme:theme, Overrides:overrides.Length==0?null:overrides);
            if (kind == "SpinBox")
            {
                double N(string key,double fallback=0)=>Get(key)?.Number()??fallback;
                common=common with
                {
                    Range=new(N("min_value"),N("max_value",100),N("step",1),N("page"),N("value"),
                        B("rounded"),B("allow_greater"),B("allow_lesser")),
                    Spin=new(S("format"),S("plural_format"),B("editable",true),B("select_all_on_focus"),
                        B("update_on_text_changed"),N("custom_arrow_step"),I("alignment"),I("format_auto_translate_mode",2))
                };
            }
            if (kind is "MarginContainer" or "GridContainer" or "CenterContainer")
                common = common with {Container=new(TopLeft:kind=="CenterContainer"&&B("use_top_left"),
                    Columns:kind=="GridContainer"?I("columns",1):1)};
            if (kind == "ScrollContainer")
                common = common with {Scroll=new(I("scroll_horizontal"),I("scroll_vertical"),
                    I("horizontal_scroll_mode",1),I("vertical_scroll_mode",1),B("follow_focus"),B("scroll_horizontal_by_default"),
                    ScrollContainer.DefaultScrollbarThickness,ScrollContainer.DefaultScrollbarThickness,0,0,
                    F("scroll_horizontal_custom_step",-1),F("scroll_vertical_custom_step",-1),B("draw_focus_border"))};
            if (kind == "ColorRect")
                common = common with {Color=Color(Get("color"))};
            if (kind == "TextureRect")
                common = common with {Image=new(texture, I("expand_mode"), I("stretch_mode"), B("flip_h"),B("flip_v"))};
            if (asButton || kind == "Label")
            {
                string text = S("text");
                int alignment = asButton?I("alignment",kind=="CheckBox"?0:1):I("horizontal_alignment");
                var font = overrides.FirstOrDefault(item => item is { Kind:"font", Name:"font" });
                var size = overrides.FirstOrDefault(item => item is { Kind:"size", Name:"font_size" });
                var spacing = overrides.FirstOrDefault(item => item is { Kind:"constant", Name:"line_spacing" });
                var fontColor = overrides.FirstOrDefault(item => item is { Kind:"color", Name:"font_color" })?.Color ?? [1,1,1,1];
                var wrap = kind=="Label"?I("autowrap_mode"):0;
                var vertical = kind=="Label"?I("vertical_alignment"):0;
                bool clipText = kind=="Label"&&B("clip_text");
                int overrun = kind=="Label"?I("text_overrun_behavior"):0;
                int lines = kind=="Label"?I("max_lines_visible",-1):-1;
                // An initially empty text control still needs its font and
                // layout when game code assigns its text after instantiation.
                var caption = new LabelRecord(text,font?.Asset ?? _font?.Asset ?? DefaultFont(),size is { Number: >0 } ? size.Number : 16,
                    spacing?.Number ?? 3,wrap,alignment,vertical,fontColor,font?.Path ?? _font?.ResourcePath,
                    ProjectDefault:font is null&&_font is not null,ClipText:clipText,Overrun:overrun,MaxLines:lines);
                if (kind == "Label")
                    label = caption with { FontFit=ReadTextFit(), Settings=Pop("label_settings") is { Value.Data:not null } settings?ReadLabelSettings(settings):null };
                else common = common with { Button=new(text,alignment,B("flat"),B("disabled"),B("toggle_mode",kind=="CheckBox"),
                    B("button_pressed"),I("action_mode")),Caption=caption };
            }
            if (kind == "RichTextLabel")
            {
                var font = overrides.FirstOrDefault(item => item is { Kind:"font", Name:"normal_font" });
                var size = overrides.FirstOrDefault(item => item is { Kind:"size", Name:"normal_font_size" });
                var color = overrides.FirstOrDefault(item => item is { Kind:"color", Name:"default_color" })?.Color ?? [1,1,1,1];
                bool selection=B("selection_enabled");
                if(selection&&!node.Properties.ContainsKey("focus_mode"))focus=2;
                common = common with
                {
                    RichText=new(S("text"),B("bbcode_enabled"),B("fit_content"),B("scroll_active",true),B("scroll_following"),
                        I("autowrap_mode",3),selection,I("visible_characters",-1),I("visible_characters_behavior"),I("horizontal_alignment"),ReadTextFit()),
                    Caption=new("",font?.Asset??_font?.Asset??DefaultFont(),size is { Number:>0 }?size.Number:16,
                        0,0,0,0,color,font?.Path??_font?.ResourcePath)
                };
            }
            VideoRecord? video = null;
            if (kind == "VideoStreamPlayer")
            {
                var stream = Pop("stream");
                string? path = stream is {Value.Data:not null}?VideoReference(stream):null;
                if (I("audio_track") != 0) throw new InvalidDataException($"{location}: only the first video audio track is supported");
                string bus = S("bus","Master");
                if (!VideoBuses().Any(item=>item.Name==bus))
                    throw new InvalidDataException($"{location}: video audio bus is not defined: {bus}");
                float speed=F("speed_scale",1);
                if (!float.IsFinite(speed)||speed<0) throw new InvalidDataException($"{location}: video speed must be finite and nonnegative");
                int buffering=I("buffering_msec",500);
                if (buffering is <1 or >2000) throw new InvalidDataException($"{location}: video buffering must be 1–2000 ms");
                video = new(path,B("autoplay"),B("loop"),B("paused"),B("expand"),F("volume_db"),bus,buffering,speed);
            }
            string[] neighbors=new[]{"left","top","right","bottom"}.Select(side=>
                Get("focus_neighbor_"+side)?.AsCall("NodePath",1).Args[0].Text()??"").ToArray();
            ui = new(anchors,offsets,minimum[0],minimum[1],I("size_flags_horizontal",1),
                I("size_flags_vertical",kind=="Label"?4:1),F("size_flags_stretch_ratio",1),focus,4,visible,
                I("mouse_filter",kind is "Label" or "VideoStreamPlayer"?2:0),common,B("clip_contents"),B("mouse_force_pass_scroll_events",true),
                I("grow_horizontal",1),I("grow_vertical",1),kind is "HBoxContainer" or "VBoxContainer"?I("alignment"):0,
                rotation,scale[0],scale[1],pivot[0],pivot[1],ThemeType:themeType,Tooltip:S("tooltip_text"),Cursor:I("mouse_default_cursor_shape"),ClipChildren:I("clip_children"),Video:video,
                BoxReverseSort:kind is "HBoxContainer" or "VBoxContainer" && B("reverse_sort"),
                FocusNeighbors:neighbors.Any(path=>path.Length!=0)?neighbors:null);
        }
        var pathData=kind switch
        {
            "Path2D"=>ReadPathCurve(Pop("curve")),
            "PathFollow2D"=>new PathRecord(Progress:F("progress"),HOffset:F("h_offset"),VOffset:F("v_offset"),
                Rotates:B("rotates",true),Cubic:B("cubic_interp",true),Loop:B("loop",true),
                ProgressRatio:Get("progress_ratio")?.Float()),
            _=>null
        };
        var animation=kind=="AnimatedSprite2D"?ReadSpriteAnimation(properties,visible):null;
        var player=kind=="AnimationPlayer"?ReadAnimationPlayer(properties):null;
        FileDialogRecord? dialog = kind=="FileDialog" ? new(S("title"),I("file_mode",4),I("access"),
            B("use_native_dialog"),Get("filters") is { } filters
                ? filters.Data is Call {Name:"PackedStringArray"} strings
                    ? strings.Args.Select(item=>item.Text()).ToArray()
                    : throw filters.Error("expected PackedStringArray filters")
                : []) : null;
        AudioRecord? audio = kind=="AudioStreamPlayer"?Audio(Pop("stream"), F("volume_db"), S("bus","Master")):null;
        ParallaxRecord? parallax=null;
        if (kind == "Parallax2D")
        {
            var scrollScale=V("scroll_scale",1,1);var offset=V("scroll_offset");var period=V("repeat_size");
            parallax=new(scrollScale[0],scrollScale[1],offset[0],offset[1],period[0],period[1],I("repeat_times",1));
        }
        SubViewportRecord? viewport = kind == "SubViewport"
            ? ReadSubViewport(Get("size"), B("transparent_bg"), I("render_target_update_mode",2), B("gui_disable_input"), location) : null;
        if (viewport is not null) _ = B("disable_3d");
        SubViewportContainerRecord? display = kind == "SubViewportContainer"
            ? ReadViewportDisplay(node, B("stretch"), I("stretch_shrink",1), location) : null;
        var script = Pop("script");
        var fields = new Dictionary<string,ExportField>(StringComparer.Ordinal);
        string? scriptName = script is not null && script.Value.Data is not null ? BindScript(External(script),properties,fields) : null;
        if (properties.FirstOrDefault() is { Key: not null } unexpected)
            throw unexpected.Value.Value.Error($"{location}: unsupported property {unexpected.Key}");

        return new(parent,node.Name,kind,scriptName,position[0],position[1],width,height,layer,kind=="Sprite2D"?texture:null,centered,fields,material,
            audio,ui,label,asNode?new(rotation,scale[0],scale[1],skew):null,camera,Tiles:tiles,Timer:timer,Animation:animation,AnimationPlayer:player,ProcessMode:process,Owner:owner,
            Unique:unique,Z:z,TextureFilter:filter,BehindParent:behind,ZRelative:zRelative,Hframes:hframes,Vframes:vframes,Frame:frame,
            FileDialog:dialog,TextureRepeat:repeat,SpriteOffsetX:spriteOffset[0],SpriteOffsetY:spriteOffset[1],Node2DVisible:visible,BackBuffer:buffer,
            OffscreenViewport:viewport,ViewportDisplay:display,
            Groups:node.Groups.Count==0?null:node.Groups.Order(StringComparer.Ordinal).ToArray(),
            YSort:ySort,Shape:shape,Path:pathData,Parallax:parallax);
    }

    private static float[] Color(Value? raw) => raw?.AsCall("Color",4).Args.Select(v=>v.Float()).ToArray() ?? [1,1,1,1];

    private AudioRecord Audio(AuthoredValue? stream, float volume, string bus)
    {
        if (bus != "Master")
            throw new InvalidDataException($"Source export currently supports only the Master audio bus: {bus}");
        if (stream is null || stream.Value.Data is null) return new(null,null,0,0,false,0,0,0,volume,bus);
        string path=External(stream);
        var file=FilePath(path);
        var ext=Path.GetExtension(path).ToLowerInvariant();
        var settings = HasImport(file)
            ? GodotText.Read(FilePath(path+".import"), path+".import").FirstOrDefault(s=>s.Kind=="params")?.Properties : null;
        if (ext is ".ogg" or ".mp3")
        {
            using AudioStream decoded = ext == ".ogg" ? AudioStreamOggVorbis.LoadFromFile(file) : AudioStreamMP3.LoadFromFile(file);
            bool loop=settings?.GetValueOrDefault("loop")?.Bool() ?? false;
            double offset=settings?.GetValueOrDefault("loop_offset")?.Number() ?? 0;
            return new(Store("audio", ext, decoded.GetRuntimePayload()!),ext[1..],0,0,loop,0,0,offset,volume,bus);
        }
        if (ext != ".wav")
            throw stream.Value.Error($"unsupported audio source {path}; expected PCM8/PCM16 WAV, Ogg Vorbis or MP3");
        var options = new Godot.Collections.Dictionary();
        foreach (var key in new[]{"edit/loop_mode","edit/loop_begin","edit/loop_end"})
            if (settings?.GetValueOrDefault(key) is {} option && option.Int() != -1)
                options[key]=option.Int();
        if (settings?.GetValueOrDefault("force/mono")?.Bool() == true ||
            settings?.GetValueOrDefault("force/8_bit")?.Bool() == true ||
            settings?.GetValueOrDefault("force/max_rate")?.Bool() == true ||
            settings?.GetValueOrDefault("edit/trim")?.Bool() == true ||
            settings?.GetValueOrDefault("edit/normalize")?.Bool() == true)
            throw stream.Value.Error($"WAV import processing is not supported: {path}");
        using var wav = AudioStreamWav.LoadFromFile(file,options);
        return new(Store("audio",".pcm16",wav.GetRuntimePayload()!),"pcm16",wav.SampleRate,wav.Channels,
            wav.Loop,wav.LoopBegin,wav.LoopEnd,0,volume,bus);
    }
}
