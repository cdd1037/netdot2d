using Godot;
using NetDot2D.Pack;
using System.Reflection;

public partial class Export
{
    private readonly Dictionary<Node,HashSet<string>> _authoredGroups=new();
    private NodeRecord[] ExportScene(string path)
    {
        if(!path.StartsWith("res://",StringComparison.Ordinal)||!path.EndsWith(".tscn",StringComparison.Ordinal))
            throw new InvalidDataException($"expected project scene path: {path}");
        var scene=ResourceLoader.Load<PackedScene>(path)??throw new IOException(path);
        CheckScene(scene.GetState(),new());
        var root=scene.Instantiate();
        try
        {
            _authoredGroups.Clear();
            CheckProperties(scene.GetState(),root,new());_nodes.Clear();_indices.Clear();Visit(root,-1,path);
            BindViewportTextures(root,path);
            BindConnections(path);
            return _nodes.ToArray();
        }
        finally{root.Free();}
    }
    private static void CheckScene(SceneState s,HashSet<ulong> seen)
    {
        if(!seen.Add(s.GetInstanceId()))return;
        for(int i=0;i<s.GetConnectionCount();i++)
            if(s.GetConnectionSignal(i)!="pressed"||s.GetConnectionBinds(i).Count!=0||
                s.GetConnectionUnbinds(i)!=0||s.GetConnectionFlags(i)!=(uint)GodotObject.ConnectFlags.Persist)
                throw new InvalidDataException($"{s.GetPath()}: only ordinary editor-wired pressed signals without binds are supported");
        if(s.GetBaseSceneState() is { } b)CheckScene(b,seen);
        for(int i=0;i<s.GetNodeCount();i++)
        {
            if(s.GetNodeInstance(i) is { } p)CheckScene(p.GetState(),seen);
            for(int j=0;j<s.GetNodePropertyCount(i);j++)
            {
                string name=s.GetNodePropertyName(i,j);
                var value=s.GetNodePropertyValue(i,j);
                if(name=="script" && value.VariantType!=Variant.Type.Nil && value.AsGodotObject() is not CSharpScript)
                    throw new InvalidDataException($"{s.GetPath()}:{s.GetNodePath(i)}: only C# scripts are supported");
            }
        }
    }
    private void CheckProperties(SceneState s,Node root,HashSet<(ulong,ulong)> seen)
    {
        if(!seen.Add((s.GetInstanceId(),root.GetInstanceId())))return;
        if(s.GetBaseSceneState() is { } b)CheckProperties(b,root,seen);
        for(int i=0;i<s.GetNodeCount();i++)
        {
            var path=s.GetNodePath(i);
            var node=root.GetNodeOrNull<Node>(path)??throw new InvalidDataException($"{s.GetPath()}:{path}: missing node");
            foreach(var group in s.GetNodeGroups(i))
            {
                if(!_authoredGroups.TryGetValue(node,out var saved))_authoredGroups[node]=saved=new(StringComparer.Ordinal);
                saved.Add(group.ToString());
            }
            if(s.GetNodeInstance(i) is { } p)CheckProperties(p.GetState(),node,seen);
            for(int j=0;j<s.GetNodePropertyCount(i);j++)
            {
                string n=s.GetNodePropertyName(i,j);
                bool known=n is "script" or "process_mode" or "unique_name_in_owner" || node is CanvasItem&&n is "z_index" or "texture_filter" or "texture_repeat" or "z_as_relative" or "show_behind_parent" or "y_sort_enabled" || node is Sprite2D or TextureRect or ColorRect or TextureButton && n=="material" || node switch
                {
                    TileMapLayer => NodeTransformProperty(n)||n is "tile_set" or "tile_map_data" or "enabled" or "visible" or "rendering_quadrant_size" ||
                        (n is "collision_enabled" or "navigation_enabled" or "occlusion_enabled" && !s.GetNodePropertyValue(i,j).AsBool()),
                    Camera2D => NodeTransformProperty(n)||n is "enabled" or "zoom" or "offset" or "anchor_mode" or "ignore_rotation"
                        or "limit_enabled" or "limit_left" or "limit_top" or "limit_right" or "limit_bottom" or "limit_smoothed"
                        or "position_smoothing_enabled" or "position_smoothing_speed" or "process_callback",
                    AnimatedSprite2D => NodeTransformProperty(n)||n is "sprite_frames" or "animation" or "autoplay" or "frame" or
                        "frame_progress" or "speed_scale" or "centered" or "offset" or "flip_h" or "flip_v" or "visible",
                    BackBufferCopy => NodeTransformProperty(n)||n is "rect" or "copy_mode" or "visible",
                    Sprite2D => NodeTransformProperty(n)||n is "texture" or "centered" or "material" or "hframes" or "vframes" or "frame" or "offset" or "visible",
                    Node2D => NodeTransformProperty(n)||n=="visible",
                    CanvasLayer => n=="layer",
                    AnimationPlayer => n is "root_node" or "libraries" or "autoplay" or "speed_scale" or "callback_mode_process"||n.StartsWith("libraries/",StringComparison.Ordinal),
                    AnimationTree => n is "root_node" or "anim_player" or "active" or "tree_root" or "advance_expression_base_node" or "callback_mode_process",
                    Godot.Timer => n is "wait_time" or "process_callback" or "one_shot" or "autostart" or "ignore_time_scale",
                    AudioStreamPlayer => n is "stream" or "volume_db" or "bus",
                    FileDialog => n is "title" or "file_mode" or "access" or "filters" or "use_native_dialog",
                    SubViewport => n is "size" or "transparent_bg" or "render_target_update_mode" or "disable_3d" or "gui_disable_input",
                    Window when node.GetClass()=="Window" => n is "title" or "position" or "size" or "visible" or "borderless" or "theme" or "theme_type_variation",
                    Control => n is "anchor_left" or "anchor_top" or "anchor_right" or "anchor_bottom" or
                        "offset_left" or "offset_top" or "offset_right" or "offset_bottom" or
                        "layout_mode" or "anchors_preset" or "grow_horizontal" or "grow_vertical" or "custom_minimum_size" or "focus_mode" or
                        "size_flags_horizontal" or "size_flags_vertical" or "size_flags_stretch_ratio" ||
                        n is "mouse_filter" or "visible" or "rotation" or "scale" or "pivot_offset" ||
                        CommonUiProperty((Control)node,n,s.GetNodePropertyValue(i,j)) ||
                        (node is SubViewportContainer && n is "stretch" or "stretch_shrink") ||
                        (node is BoxContainer && n is "theme_override_constants/separation" or "alignment") ||
                        (node is Label && n is "text" or "horizontal_alignment" or "vertical_alignment" or "autowrap_mode" or
                          "clip_text" or "text_overrun_behavior" or "max_lines_visible" or "label_settings" or
                          "resize_font_to_fit" or "minimum_font_size" or "maximum_font_size" or
                          "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or
                          "theme_override_constants/line_spacing" or "theme_override_colors/font_color"),
                    _=>false
                };
                if(!known && !(n=="metadata/_tab_index"&&node.GetParent() is TabContainer) && node.GetType().GetProperty(n,BindingFlags.Public|BindingFlags.Instance)?.IsDefined(typeof(ExportAttribute),true)!=true)
                    throw new InvalidDataException($"{s.GetPath()}:{path}: unsupported property {n}");
            }
        }
    }
    private static bool NodeTransformProperty(string name)=>name is "position" or "rotation" or "scale" or "skew";
    private void Visit(Node n,int parent,string path)
    {
        string here=$"{path}/{n.Name}";
        string kind=n.GetClass();
        if(kind is not ("Node" or "Node2D" or "TileMapLayer" or "Camera2D" or "Sprite2D" or "AnimatedSprite2D" or "AnimationPlayer" or "AnimationTree" or "CanvasLayer" or "Button" or "Control" or "HBoxContainer" or "VBoxContainer" or "ColorRect" or "TextureRect" or "Panel" or "PanelContainer" or "MarginContainer" or "CenterContainer" or "GridContainer" or "ScrollContainer" or "CheckButton" or "CheckBox" or "HSlider" or "VSlider" or "ProgressBar" or "HSeparator" or "Label" or "OptionButton" or "TabContainer" or "Tree" or "LineEdit" or "HFlowContainer" or "SpinBox" or "TextureButton" or "RichTextLabel" or "FileDialog" or "Window" or "SubViewport" or "SubViewportContainer" or "BackBufferCopy" or "AudioStreamPlayer" or "Timer"))
            throw new InvalidDataException($"{here}: unsupported node {kind}");
        if(n is Control control && parent>=0 && n.GetParent() is not (CanvasLayer or Control or Window or SubViewport) &&
            (n.GetParent() is not Node2D || control.AnchorLeft!=0||control.AnchorRight!=0||control.AnchorTop!=0||control.AnchorBottom!=0))
            throw new InvalidDataException($"{here}: Control under Node2D requires zero anchors");
        if(n is SubViewportContainer&&n.GetChildren().OfType<SubViewport>().Count()>1)
            throw new InvalidDataException($"{here}: only one SubViewport per container is supported");
        if(n is SubViewport)
            for(var ancestor=n.GetParent();ancestor is not null;ancestor=ancestor.GetParent())
                if(ancestor is SubViewport)
                    throw new InvalidDataException($"{here}: nested SubViewport rendering is not supported");
        if(kind=="Window"&&n.GetChildren().Any(child=>child is not Control))
            throw new InvalidDataException($"{here}: embedded Window requires Control children");
        string? script=null;
        var fields=new Dictionary<string,ExportField>(StringComparer.Ordinal);
        if(n.GetScript().AsGodotObject() is Script source)
        {
            if(source is not CSharpScript)throw new InvalidDataException($"{here}: only C# scripts are supported");
            var type=n.GetType();
            script=type.FullName ?? throw new InvalidDataException(here);
            if(!script.Split('.').All(IsId)||type.GetConstructor(Type.EmptyTypes) is null || type.IsAbstract || !type.IsPublic)
                throw new InvalidDataException($"{here}: unsupported C# script class {script}");
            if(type.GetFields(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).Any(f=>f.IsDefined(typeof(ExportAttribute),true)))
                throw new InvalidDataException($"{here}: [Export] fields not supported; use a public property");
            var map=new SortedDictionary<string,string>(StringComparer.Ordinal);
            foreach(var prop in type.GetProperties(BindingFlags.Public|BindingFlags.Instance)
                         .Where(p=>p.IsDefined(typeof(ExportAttribute),true)).OrderBy(p=>p.Name,StringComparer.Ordinal))
            {
                if(!IsId(prop.Name)||prop.SetMethod?.IsPublic!=true)
                    throw new InvalidDataException($"{here}: unsupported export setter {prop.Name}");
                object? v=prop.GetValue(n);
                if(prop.PropertyType==typeof(int))
                {
                    fields.Add(prop.Name,new("int",(int)v!,null));map.Add(prop.Name,"Number");
                }
                else if(prop.PropertyType==typeof(string))
                {
                    fields.Add(prop.Name,new("string",0,null,(string?)v));map.Add(prop.Name,"String");
                }
                else if(prop.PropertyType==typeof(Texture2D))
                {
                    fields.Add(prop.Name,new("texture",0,Asset((Texture2D?)v,here)));map.Add(prop.Name,"Texture");
                }
                else if(prop.PropertyType==typeof(NodePath))
                {
                    fields.Add(prop.Name,new("node_path",0,null,v?.ToString()));map.Add(prop.Name,"NodePath");
                }
                else if(prop.PropertyType==typeof(PackedScene))
                {
                    string? reference=(v as PackedScene)?.ResourcePath;
                    if(reference is not null)
                    {
                        if(!reference.StartsWith("res://",StringComparison.Ordinal)||!reference.EndsWith(".tscn",StringComparison.Ordinal))
                            throw new InvalidDataException($"{here}:{prop.Name}: expected an external PackedScene");
                        _referencedScenes.Add(reference);
                    }
                    fields.Add(prop.Name,new("scene",0,null,reference));map.Add(prop.Name,"Scene");
                }
                else throw new InvalidDataException($"{here}:{prop.Name}: unsupported C# export type {prop.PropertyType.Name}");
            }
            _scripts.TryAdd(script,map);
        }
        Vector2 pos = n is Node2D n2 ? n2.Position : n is Button b ? b.Position : Vector2.Zero;
        Vector2 size = n is Button btn ? btn.Size : Vector2.Zero;
        int index=_nodes.Count;_indices.Add(n,index);
        _nodes.Add(new(parent,n.Name,kind,script,pos.X,pos.Y,size.X,size.Y,n is CanvasLayer layer?layer.Layer:0,
            n is Sprite2D s&&s.Texture is not ViewportTexture ? Asset(s.Texture,here,true) : null,n is Sprite2D {Centered:true},fields,n is Sprite2D or TextureRect or ColorRect or TextureButton ? ReadMaterial((CanvasItem)n,here) : null,n is AudioStreamPlayer audio ? ReadAudio(audio,here) : null,n is Control c ? ReadUi(c,here) : null,n is Label l?ReadLabel(l,here):null,
            n is Node2D transformed?new(transformed.Rotation,transformed.Scale.X,transformed.Scale.Y,transformed.Skew):null,
            n is Camera2D camera?new(camera.Enabled,camera.Zoom.X,camera.Zoom.Y,camera.Offset.X,camera.Offset.Y,(int)camera.AnchorMode,camera.IgnoreRotation,
                camera.LimitEnabled,camera.LimitLeft,camera.LimitTop,camera.LimitRight,camera.LimitBottom,camera.LimitSmoothed,
                camera.PositionSmoothingEnabled,camera.PositionSmoothingSpeed,(int)camera.ProcessCallback,
                camera.RotationSmoothingEnabled,camera.RotationSmoothingSpeed,camera.DragHorizontalEnabled,camera.DragVerticalEnabled,
                camera.DragHorizontalOffset,camera.DragVerticalOffset,camera.DragLeftMargin,camera.DragTopMargin,camera.DragRightMargin,camera.DragBottomMargin):null,
            n is TileMapLayer tiles?ReadTiles(tiles,here):null,
            n is Godot.Timer timer?new(timer.WaitTime,(int)timer.ProcessCallback,timer.OneShot,timer.Autostart,timer.IgnoreTimeScale):null,
            n is AnimatedSprite2D animated?ReadAnimation(animated,here):null,
            n is AnimationPlayer animationPlayer?ReadAnimationPlayer(animationPlayer,here):null,(int)n.ProcessMode,
            n.Owner is {} owner&&_indices.TryGetValue(owner,out int ownerIndex)?ownerIndex:-1,n.UniqueNameInOwner,n is CanvasItem item?item.ZIndex:0,n is CanvasItem filter?(int)filter.TextureFilter:0,n is CanvasItem {ShowBehindParent:true},n is not CanvasItem {ZAsRelative:false},
            n is Sprite2D hs?hs.Hframes:1,n is Sprite2D vs?vs.Vframes:1,n is Sprite2D fs?fs.Frame:0,
            n is FileDialog dialog ? new(dialog.Title,(int)dialog.FileMode,(int)dialog.Access,dialog.UseNativeDialog,dialog.Filters):null,n is CanvasItem repeat?(int)repeat.TextureRepeat:0,
            AnimationTree:n is AnimationTree tree?ReadAnimationTree(tree,here):null,
            SpriteOffsetX:n is Sprite2D sx?sx.Offset.X:0,SpriteOffsetY:n is Sprite2D sy?sy.Offset.Y:0,
            Node2DVisible:n is not Node2D {Visible:false},
            Window:kind=="Window"&&n is Window win?ReadWindow(win,here):null,
            OffscreenViewport:n is SubViewport viewport?new(viewport.Size.X,viewport.Size.Y,viewport.TransparentBg,(int)viewport.RenderTargetUpdateMode,viewport.GuiDisableInput):null,
            ViewportDisplay:n is SubViewportContainer display?new(display.Stretch,display.StretchShrink):null,
            BackBuffer:n is BackBufferCopy copy?new((int)copy.CopyMode,copy.Rect.Position.X,copy.Rect.Position.Y,copy.Rect.Size.X,copy.Rect.Size.Y):null,
            Groups:_authoredGroups.GetValueOrDefault(n)?.Order(StringComparer.Ordinal).ToArray(),YSort:n is CanvasItem {YSortEnabled:true}));
        foreach(var child in n.GetChildren())Visit(child,index,here);
    }
    private void BindViewportTextures(Node root,string scene)
    {
        foreach(var (node,index) in _indices)
        {
            var texture=node switch
            {
                Sprite2D {Texture:ViewportTexture sprite}=>sprite,
                TextureRect {Texture:ViewportTexture control}=>control,
                _=>null
            };
            if(texture is null)continue;
            var owner=texture.GetLocalScene()??node.Owner??root;
            if(owner.GetNodeOrNull<SubViewport>(texture.ViewportPath) is not {} viewport||
                !_indices.TryGetValue(viewport,out int target))
                throw new InvalidDataException($"{scene}:{node.Name}: ViewportTexture path '{texture.ViewportPath}' must refer to an exported SubViewport");
            _nodes[index]=_nodes[index] with {ViewportTexture=target};
        }
    }
    private WindowRecord ReadWindow(Window window,string here)
    {
        var font=ThemeDB.GetDefaultTheme().GetFont("title_font","Window");
        var asset=SaveFontAsset(font,here,out var path);
        return new(window.Title,window.Position.X,window.Position.Y,window.Size.X,window.Size.Y,
            window.Visible,window.Borderless,window.Theme is {} theme?ReadTheme(theme,here):null,
            window.ThemeTypeVariation.ToString() is {Length:>0} variation?variation:null,asset,path);
    }
    private void BindConnections(string scene)
    {
        foreach(var (node,index) in _indices)
        {
            if(node is not BaseButton)continue;
            var connections=new List<PressedConnection>();
            foreach(var item in node.GetSignalConnectionList("pressed"))
            {
                var cb=item["callable"].AsCallable();
                if(cb.Target is not Node target||!_indices.TryGetValue(target,out int dest)||_nodes[dest].Script is not {} script||
                    !IsId(cb.Method.ToString())||target.GetType().GetMethod(cb.Method.ToString(),BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance,
                        null,Type.EmptyTypes,null) is not {ReturnType:{} ret}||ret!=typeof(void))
                    throw new InvalidDataException($"{scene}:{node.Name}: pressed handler needs a scripted target and parameterless void method");
                string method=cb.Method.ToString();
                connections.Add(new(dest,method));_pressedBindings.Add((script,method));
            }
            if(connections.Count>0)_nodes[index]=_nodes[index] with {Pressed=connections.ToArray()};
        }
    }
}
