using Godot;
using NetDot2D.Pack;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

public partial class Export : Node
{
    private readonly SortedDictionary<string,SortedDictionary<string,string>> _scripts = new(StringComparer.Ordinal);
    private readonly List<NodeRecord> _nodes=[];
    private readonly SortedSet<(string Script,string Method)> _pressedBindings=[];
    private readonly SortedSet<string> _referencedScenes=new(StringComparer.Ordinal);
    private readonly Dictionary<Node,int> _indices=new();
    private readonly SortedDictionary<string,AnimationLibraryRecord> _animationLibraries=new(StringComparer.Ordinal);
    private readonly SortedDictionary<string,string> _shaders=new(StringComparer.Ordinal);
    private string _out = "";
    public override void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            if(args.Length<2 || !args[0].StartsWith("res://",StringComparison.Ordinal))
                throw new ArgumentException("Usage: -- res://Main.tscn OUTPUT_DIRECTORY [res://Extra.tscn ...] [--texture res://Image.svg ...] [--shader res://Effect.gdshader ...] [--animation-library res://Library.tres ...]");
            _out=Path.GetFullPath(args[1]);
            if(Directory.Exists(_out) && Directory.EnumerateFileSystemEntries(_out).Any())
                throw new IOException("Output directory must be empty");
            Directory.CreateDirectory(_out);
            var projectFont=ReadProjectFont();
            var projectTheme=ReadProjectTheme();
            var nodes=ExportScene(args[0]);
            var extra=new SortedDictionary<string,NodeRecord[]>(StringComparer.Ordinal);
            var textures=new SortedDictionary<string,string>(StringComparer.Ordinal);
            for(int i=2;i<args.Length;i++)
            {
                string path=args[i];
                if(path=="--texture")
                {
                    if(++i==args.Length)throw new InvalidDataException("--texture requires a res:// SVG or PNG path");
                    path=args[i];
                    if(textures.ContainsKey(path))throw new InvalidDataException($"duplicate texture path {path}");
                    textures.Add(path,ExportNamedTexture(path));
                }
                else if(path=="--shader")
                {
                    if(++i==args.Length)throw new InvalidDataException("--shader requires a res:// .gdshader path");
                    path=args[i];
                    if(!PackResourcePath.IsShader(path)||ResourceLoader.Load<Shader>(path) is not {} shader)
                        throw new InvalidDataException($"--shader: expected an external Godot shader: {path}");
                    WriteShader(shader,path,"--shader");
                }
                else if(path=="--animation-library")
                {
                    if(++i==args.Length||!IsAnimationLibraryPath(args[i])||ResourceLoader.Load<AnimationLibrary>(args[i]) is not {} library)
                        throw new InvalidDataException("--animation-library: expected a project AnimationLibrary .tres or .res");
                    AddNamedLibrary(args[i],library);
                }
                else if(!extra.TryAdd(path,ExportScene(path)))
                    throw new InvalidDataException($"duplicate scene path {path}");
            }
            while(_referencedScenes.FirstOrDefault(p=>p!=args[0]&&!extra.ContainsKey(p)) is {} referred)
                extra.Add(referred,ExportScene(referred));
            var scenes=extra.ToDictionary(c=>c.Key,c=>c.Value,StringComparer.Ordinal);
            var pack=new ScenePack(7,(int)ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt64(),
                (int)ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt64(),nodes,ReadActions(),
                (int)ProjectSettings.GetSetting("physics/common/physics_ticks_per_second").AsInt64(),scenes,ReadCanvas(),ReadUserData(),args[0],projectFont,textures.Count>0?textures.ToDictionary():null,_shaders.Count>0?_shaders.ToDictionary():null,projectTheme,ProjectSettings.GetSetting("application/config/version").AsString(),AnimationLibraries:_animationLibraries.Count==0?null:_animationLibraries.ToDictionary(),AudioBuses:ReadAudioBuses(),TooltipDelay:ProjectSettings.GetSetting("gui/timers/tooltip_delay_sec").AsDouble(),
                EmbedSubwindows:ProjectSettings.GetSetting("display/window/subwindows/embed_subwindows",true).AsBool());
            File.WriteAllBytes(Path.Combine(_out,"scene.json"),JsonSerializer.SerializeToUtf8Bytes(pack,PackJson.Default.ScenePack));
            WriteBindings();
            GD.Print($"PACK nodes={nodes.Length} extra_scenes={scenes.Count} scripts={_scripts.Count} named_textures={textures.Count} named_shaders={_shaders.Count}");
            GetTree().Quit();
        }
        catch(Exception e){ GD.PushError(e.Message); GetTree().Quit(1); }
    }
    private NodeRecord[] ExportScene(string path)
    {
        if(!path.StartsWith("res://",StringComparison.Ordinal)||!path.EndsWith(".tscn",StringComparison.Ordinal))
            throw new InvalidDataException($"expected project scene path: {path}");
        var scene=ResourceLoader.Load<PackedScene>(path)??throw new IOException(path);
        CheckScene(scene.GetState(),new());
        var root=scene.Instantiate();
        try
        {
            CheckProperties(scene.GetState(),root,new());_nodes.Clear();_indices.Clear();Visit(root,-1,path);
            BindViewportTextures(root,path);
            BindConnections(path);
            return _nodes.ToArray();
        }
        finally{root.Free();}
    }
    private static string ReadUserData()
    {
        string relative=Path.GetRelativePath(OS.GetDataDir(),OS.GetUserDataDir()).Replace('\\','/');
        if(Path.IsPathRooted(relative)||relative.Split('/').Any(p=>p is "." or ".."))
            throw new InvalidDataException("project.godot: custom user data directory is outside the platform data root");
        return relative;
    }
    private static CanvasRecord? ReadCanvas()
    {
        const string prefix="display/window/stretch/";
        string mode=ProjectSettings.GetSetting(prefix+"mode").AsString();
        string aspect=ProjectSettings.GetSetting(prefix+"aspect").AsString();
        if(ProjectSettings.GetSetting(prefix+"scale").AsDouble()!=1)
            throw new InvalidDataException($"project.godot:{prefix}scale: only 1 is supported");
        if(mode=="disabled")return null;
        if(mode!="canvas_items"||aspect is not ("keep" or "ignore" or "expand")||
           ProjectSettings.GetSetting(prefix+"scale_mode").AsString()!="fractional")
            throw new InvalidDataException($"project.godot:{prefix}: only canvas_items with keep, ignore or expand, and fractional scaling, is supported");
        return new(aspect=="keep",aspect=="expand");
    }
    private static ActionRecord[] ReadActions()
    {
        using var config=new ConfigFile();
        if(config.Load("res://project.godot")!=Error.Ok)throw new InvalidDataException("could not read project.godot");
        if(!config.HasSection("input"))return [];
        var result=new List<ActionRecord>();
        foreach(string name in config.GetSectionKeys("input"))
        {
            string path="input/"+name;
            float deadzone=InputMap.ActionGetDeadzone(name);
            if(!float.IsFinite(deadzone)||deadzone<0||deadzone>1)
                throw new InvalidDataException($"project.godot:{path}: invalid deadzone");
            var bindings=new List<InputBinding>();
            foreach(var e in InputMap.ActionGetEvents(name))
            {
                if(e is InputEventKey key && !key.ShiftPressed && !key.AltPressed && !key.CtrlPressed && !key.MetaPressed)
                {
                    bool physical=key.PhysicalKeycode!=0;
                    var code=(int)(physical?key.PhysicalKeycode:key.Keycode);
                    if(SupportedKey(code)) {bindings.Add(new(physical?1:0,code));continue;}
                }
                if(e is InputEventMouseButton mouse && mouse.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle &&
                   !mouse.ShiftPressed&&!mouse.AltPressed&&!mouse.CtrlPressed&&!mouse.MetaPressed)
                {bindings.Add(new(2,(int)mouse.ButtonIndex));continue;}
                throw new InvalidDataException($"project.godot:{path}: unsupported event {e.AsText()}");
            }
            result.Add(new(name,deadzone,bindings.Distinct().ToArray()));
        }
        return result.OrderBy(a=>a.Name,StringComparer.Ordinal).ToArray();
    }
    private static bool SupportedKey(int code) => code is >=32 and <=126 ||
        code==(int)Key.Up || code==(int)Key.Down || code==(int)Key.Left || code==(int)Key.Right ||
        code==(int)Key.Tab || code==(int)Key.Enter || code==(int)Key.Backspace || code==(int)Key.Escape||
        code==(int)Key.Ctrl||code>=(int)Key.F1&&code<=(int)Key.F24;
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
    private static void CheckProperties(SceneState s,Node root,HashSet<(ulong,ulong)> seen)
    {
        if(!seen.Add((s.GetInstanceId(),root.GetInstanceId())))return;
        if(s.GetBaseSceneState() is { } b)CheckProperties(b,root,seen);
        for(int i=0;i<s.GetNodeCount();i++)
        {
            var path=s.GetNodePath(i);
            var node=root.GetNodeOrNull<Node>(path)??throw new InvalidDataException($"{s.GetPath()}:{path}: missing node");
            if(s.GetNodeInstance(i) is { } p)CheckProperties(p.GetState(),node,seen);
            for(int j=0;j<s.GetNodePropertyCount(i);j++)
            {
                string n=s.GetNodePropertyName(i,j);
                bool known=n is "script" or "process_mode" or "unique_name_in_owner" || node is CanvasItem&&n is "z_index" or "texture_filter" or "texture_repeat" or "z_as_relative" or "show_behind_parent" || node is Sprite2D or TextureRect or ColorRect or TextureButton && n=="material" || node switch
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
                camera.PositionSmoothingEnabled,camera.PositionSmoothingSpeed,(int)camera.ProcessCallback):null,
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
            BackBuffer:n is BackBufferCopy copy?new((int)copy.CopyMode,copy.Rect.Position.X,copy.Rect.Position.Y,copy.Rect.Size.X,copy.Rect.Size.Y):null));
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
    private TileMapRecord ReadTiles(TileMapLayer layer,string path)
    {
        var map=layer.TileSet;
        var occupied=layer.GetUsedCells();
        if(map is null)
        {
            if(occupied.Count!=0)throw new InvalidDataException($"{path}: missing TileSet");
            return new(0,0,layer.Enabled,layer.Visible,[],[]);
        }
        if(map.TileShape!=TileSet.TileShapeEnum.Square)
            throw new InvalidDataException($"{path}: only orthogonal TileSet grids are supported");
        var size=map.TileSize;
        var defs=new List<TileRecord>();
        var lookup=new Dictionary<(int,Vector2I,int),int>();
        var atlases=new Dictionary<int,string>();
        var cells=new List<int>(checked(occupied.Count*3));
        bool AddDefinition(int source,TileSetAtlasSource atlas,Vector2I uv,int alt,TileData tile,
            bool flipX,bool flipY,bool transpose,string here,out int def)
        {
            var key=(source,uv,alt);
            if(lookup.TryGetValue(key,out def))return true;
            var region=atlas.GetTileTextureRegion(uv,0);
            if(region.Size!=size||
                tile.TextureOrigin!=Vector2I.Zero||tile.Transpose||transpose||
                tile.Material is not null||tile.ZIndex!=0||tile.Modulate!=Colors.White)return false;
            TileFrameRecord[]? frames=null;
            int count=atlas.GetTileAnimationFramesCount(uv);
            if(count>1)
            {
                if(atlas.GetTileAnimationMode(uv)!=TileSetAtlasSource.TileAnimationMode.Default)return false;
                double speed=atlas.GetTileAnimationSpeed(uv),end=0;
                if(speed<=0||!double.IsFinite(speed))return false;
                frames=new TileFrameRecord[count];
                for(int frame=0;frame<count;frame++)
                {
                    var rect=atlas.GetTileTextureRegion(uv,frame);
                    double duration=atlas.GetTileAnimationFrameDuration(uv,frame);
                    if(rect.Size!=size||duration<=0||!double.IsFinite(duration))return false;
                    end+=duration;
                    frames[frame]=new(rect.Position.X,rect.Position.Y,end/speed);
                }
            }
            if(!atlases.TryGetValue(source,out var asset))
            {
                asset=Asset(atlas.Texture,here)??throw new InvalidDataException($"{here}: missing atlas PNG");
                atlases.Add(source,asset);
            }
            lookup.Add(key,def=defs.Count);
            defs.Add(new(asset,source,uv.X,uv.Y,alt,region.Position.X,region.Position.Y,
                tile.FlipH!=flipX,tile.FlipV!=flipY,frames));
            return true;
        }
        foreach(var xy in occupied.OrderBy(p=>p.Y).ThenBy(p=>p.X))
        {
            int source=layer.GetCellSourceId(xy),alt=layer.GetCellAlternativeTile(xy);
            var uv=layer.GetCellAtlasCoords(xy);
            string here=$"{path}: cell {xy}";
            if(!map.HasSource(source)||map.GetSource(source) is not TileSetAtlasSource atlas||
                !atlas.HasTile(uv)||layer.GetCellTileData(xy) is not {} tile)
                throw new InvalidDataException($"{here}: only atlas tiles are supported");
            if(!AddDefinition(source,atlas,uv,alt,tile,layer.IsCellFlippedH(xy),layer.IsCellFlippedV(xy),layer.IsCellTransposed(xy),here,out int def))
                throw new InvalidDataException($"{here}: requires a cell-sized tile with default origin, material, modulation and Z, without transpose or random animation start");
            cells.Add(xy.X);cells.Add(xy.Y);cells.Add(def);
        }
        // Include compatible atlas definitions for cells created after the scene loads.
        for(int i=0;i<map.GetSourceCount();i++)
        {
            var source=map.GetSourceId(i);
            if(map.GetSource(source) is not TileSetAtlasSource atlas)continue;
            for(int j=0;j<atlas.GetTilesCount();j++)
            {
                var uv=atlas.GetTileId(j);
                for(int k=0;k<atlas.GetAlternativeTilesCount(uv);k++)
                {
                    int alt=atlas.GetAlternativeTileId(uv,k);
                    if(atlas.GetTileData(uv,alt) is {} tile)
                        AddDefinition(source,atlas,uv,alt,tile,false,false,false,path,out _);
                }
            }
        }
        return new(size.X,size.Y,layer.Enabled,layer.Visible,defs.ToArray(),cells.ToArray());
    }
    private static bool IsAnimationLibraryPath(string path)=>PackResourcePath.IsAnimationLibrary(path);
    private void AddNamedLibrary(string path,AnimationLibrary library)
    {
        if(!_animationLibraries.ContainsKey(path))_animationLibraries.Add(path,ReadAnimationLibrary(library,path));
    }
    private AnimationPlayerRecord ReadAnimationPlayer(AnimationPlayer player,string here)
    {
        var bindings=new List<AnimationLibraryBinding>();
        foreach(var name in player.GetAnimationLibraryList())
        {
            var library=player.GetAnimationLibrary(name);
            string path=library.ResourcePath;
            if(IsAnimationLibraryPath(path)){AddNamedLibrary(path,library);bindings.Add(new(name,path,null));}
            else bindings.Add(new(name,null,ReadAnimationLibrary(library,here+":"+name)));
        }
        return new(player.RootNode.ToString(),player.Autoplay,player.SpeedScale,(int)player.CallbackModeProcess,[],bindings.ToArray());
    }
    private AnimationLibraryRecord ReadAnimationLibrary(AnimationLibrary library,string here)
    {
        if(library.ResourceLocalToScene)throw new InvalidDataException($"{here}: scene-local animation libraries are unsupported");
        var clips=new List<TrackClipRecord>();
        foreach(var name in library.GetAnimationList())
        {
            var animation=library.GetAnimation(name);
            if(!double.IsFinite(animation.Length)||animation.Length<=0)
                throw new InvalidDataException($"{here}:{name}: invalid animation duration");
            var tracks=new List<ValueTrackRecord>();
            for(int i=0;i<animation.GetTrackCount();i++)
            {
                if(!animation.TrackIsEnabled(i))continue;
                string path=animation.TrackGetPath(i).ToString(),location=$"{here}:{name}:{path}";
                string[] parts=path.Split(':',2);
                string property=parts.Length>1?parts[1]:"";
                string[] components=property.Split(':');
                string prop=components[0];
                string component=components.Length==2?components[1]:"";
                int kind=(prop,component) switch
                {
                    ("position" or "global_position" or "scale" or "offset" or "size" or "pivot_offset","")=>1,
                    ("position" or "global_position" or "scale" or "offset" or "size" or "pivot_offset","x" or "y")=>0,
                    ("rotation" or "rotation_degrees" or "skew","")=>0,
                    ("modulate" or "self_modulate","")=>2,
                    ("modulate" or "self_modulate","r" or "g" or "b" or "a")=>0,
                    ("visible","")=>3,("frame","")=>4,("texture","")=>5,
                    _=>-1
                };
                var inter=animation.TrackGetInterpolationType(i);
                if(animation.TrackGetType(i)!=Animation.TrackType.Value||kind<0||components.Length>2||
                    inter is not (Animation.InterpolationType.Linear or Animation.InterpolationType.Nearest))
                    throw new InvalidDataException($"{location}: unsupported animation track type, interpolation or property");
                var update=animation.ValueTrackGetUpdateMode(i);
                if(update is not (Animation.UpdateMode.Continuous or Animation.UpdateMode.Discrete))
                    throw new InvalidDataException($"{location}: unsupported value-track update mode");
                var keys=new TrackKeyRecord[animation.TrackGetKeyCount(i)];
                for(int k=0;k<keys.Length;k++)
                {
                    double time=animation.TrackGetKeyTime(i,k);
                    float ease=animation.TrackGetKeyTransition(i,k);
                    var value=animation.TrackGetKeyValue(i,k);
                    keys[k]=kind switch
                    {
                        0 or 4 when value.VariantType is Variant.Type.Float or Variant.Type.Int=>new(time,value.AsSingle(),0,Ease:ease),
                        1 when value.VariantType==Variant.Type.Vector2=>new(time,value.AsVector2().X,value.AsVector2().Y,Ease:ease),
                        2 when value.VariantType==Variant.Type.Color=>new(time,value.AsColor().R,value.AsColor().G,value.AsColor().B,value.AsColor().A,ease),
                        3 when value.VariantType==Variant.Type.Bool=>new(time,value.AsBool()?1:0,0),
                        5 when value.VariantType==Variant.Type.Nil||value.AsGodotObject() is Texture2D=>new(time,0,0,Texture:Asset(value.AsGodotObject() as Texture2D,location,true)),
                        _=>throw new InvalidDataException($"{location}: wrong key value type {value.VariantType}")
                    };
                }
                tracks.Add(new(parts[0],property,inter==Animation.InterpolationType.Nearest||update==Animation.UpdateMode.Discrete,kind==1,keys,kind,
                    animation.TrackGetInterpolationLoopWrap(i)));
            }
            clips.Add(new(name,animation.Length,(int)animation.LoopMode,tracks.ToArray()));
        }
        return new(clips.ToArray());
    }
    private static AnimationTreeRecord ReadAnimationTree(AnimationTree tree,string here)
    {
        if(tree.TreeRoot is not AnimationNodeStateMachine machine||
            machine.StateMachineType!=AnimationNodeStateMachine.StateMachineTypeEnum.Root||
            string.IsNullOrEmpty(tree.AnimPlayer.ToString()))
            throw new InvalidDataException($"{here}: only AnimationTree root state machines driving an AnimationPlayer are supported");
        var states=new List<AnimationStateRecord>();
        foreach(var entry in machine.GetNodeList())
        {
            string name=entry.ToString();
            if(name is "Start" or "End")continue;
            if(machine.GetNode(entry) is not AnimationNodeAnimation node||node.UseCustomTimeline||
                node.PlayMode!=AnimationNodeAnimation.PlayModeEnum.Forward)
                throw new InvalidDataException($"{here}:{name}: expected a forward animation state without custom timeline");
            var at=machine.GetNodePosition(name);states.Add(new(name,node.Animation,at.X,at.Y));
        }
        var transitions=new List<AnimationTransitionRecord>();
        for(int i=0;i<machine.GetTransitionCount();i++)
        {
            var t=machine.GetTransition(i);
            if(t.XfadeTime!=0||!string.IsNullOrEmpty(t.AdvanceCondition.ToString())||!string.IsNullOrEmpty(t.AdvanceExpression))
                throw new InvalidDataException($"{here}: crossfade and conditional state transitions are unsupported");
            transitions.Add(new(machine.GetTransitionFrom(i),machine.GetTransitionTo(i),(int)t.SwitchMode,(int)t.AdvanceMode,t.Reset,t.Priority));
        }
        var start=machine.GetNodePosition("Start");var end=machine.GetNodePosition("End");
        return new(tree.RootNode.ToString(),tree.AnimPlayer.ToString(),tree.Active,(int)tree.CallbackModeProcess,states.ToArray(),transitions.ToArray(),
            start.X,start.Y,end.X,end.Y);
    }
    private SpriteAnimationRecord ReadAnimation(AnimatedSprite2D sprite,string here)
    {
        if(sprite.SpriteFrames?.ResourceLocalToScene==true)
            throw new InvalidDataException($"{here}: per-scene mutable SpriteFrames is unsupported");
        var frames=sprite.SpriteFrames;
        var clips=new List<AnimationClipRecord>();
        if(frames is not null)
        foreach(var name in frames.GetAnimationNames())
        {
            var images=new AnimationFrameRecord[frames.GetFrameCount(name)];
            for(int i=0;i<images.Length;i++)
                images[i]=new(Asset(frames.GetFrameTexture(name,i),$"{here}:{name}[{i}]",true),frames.GetFrameDuration(name,i));
            clips.Add(new(name,frames.GetAnimationSpeed(name),(int)frames.GetAnimationLoopMode(name),images));
        }
        return new(sprite.Animation,sprite.Autoplay,sprite.Frame,sprite.FrameProgress,sprite.SpeedScale,
            sprite.Centered,sprite.Offset.X,sprite.Offset.Y,sprite.FlipH,sprite.FlipV,sprite.Visible,clips.ToArray());
    }
    private string? Asset(Texture2D? t,string here,bool frameAtlas=false)
    {
        if(t is null)return null;
        if(t is ViewportTexture)throw new InvalidDataException($"{here}: ViewportTexture requires a Sprite2D or TextureRect");
        if(t is AtlasTexture atlas)
        {
            if(!frameAtlas)throw new InvalidDataException($"{here}: AtlasTexture requires a static sprite or animation frame");
            if(atlas.Atlas is not { } sheet || sheet is AtlasTexture || atlas.Margin!=new Rect2())
                throw new InvalidDataException($"{here}: atlas needs a PNG source without margin");
            using var source=DecodePng(sheet,here);
            var r=new Rect2I((Vector2I)atlas.Region.Position,(Vector2I)atlas.Region.Size);
            if((Vector2)r.Position!=atlas.Region.Position||(Vector2)r.Size!=atlas.Region.Size||
                r.Size.X<1||r.Size.Y<1||!new Rect2I(0,0,source.GetWidth(),source.GetHeight()).Encloses(r))
                throw new InvalidDataException($"{here}: atlas region must be integer pixels inside the source");
            using var cropped=source.GetRegion(r);
            return StoreTexture(cropped);
        }
        if(t.ResourcePath.EndsWith(".svg",StringComparison.OrdinalIgnoreCase))return RasterSvg(t,t.ResourcePath);
        using var image=DecodeImage(t,here);
        return StoreTexture(image);
    }
    private string ExportNamedTexture(string path)
    {
        if(!PackResourcePath.IsTexture(path))
            throw new InvalidDataException($"--texture: expected a canonical res:// PNG or SVG path: {path}");
        using var texture=ResourceLoader.Load<Texture2D>(path)
            ??throw new InvalidDataException($"--texture: texture must be imported by Godot: {path}");
        if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            return Asset(texture,path)!;
        return RasterSvg(texture,path);
    }
    private string RasterSvg(Texture2D texture,string path)
    {
        // Headless Godot cannot read back a GPU texture. Rasterize the same SVG at its imported
        // scale with the editor's CPU decoder; package only the base image, not the mip chain.
        using var options=new ConfigFile();
        if(options.Load(path+".import")!=Error.Ok||options.GetValue("remap","importer","").AsString()!="texture")
            throw new InvalidDataException($"--texture: missing texture import metadata: {path}");
        foreach(var (key,expected) in TextureImportProfile.Concat(SvgImportProfile))
            if(key!="mipmaps/generate"&&options.GetValue("params",key).ToString()!=expected)
                throw new InvalidDataException($"--texture: unsupported import setting {path}:{key}");
        float scale=(float)options.GetValue("params","svg/scale",1f).AsDouble();
        if(!float.IsFinite(scale)||scale is <=0 or >16||texture.GetWidth() is <1 or >4096||texture.GetHeight() is <1 or >4096)
            throw new InvalidDataException($"--texture: unsupported scale or dimensions: {path}");
        using var image=new Image();
        if(image.LoadSvgFromBuffer(Godot.FileAccess.GetFileAsBytes(path),scale)!=Error.Ok||
            image.GetWidth()!=texture.GetWidth()||image.GetHeight()!=texture.GetHeight())
            throw new InvalidDataException($"--texture: unable to reproduce imported dimensions: {path}");
        if(options.GetValue("params","process/fix_alpha_border",true).AsBool())image.FixAlphaEdges();
        return StoreTexture(image);
    }
    private static Image DecodePng(Texture2D t,string here)=>DecodeImage(t,here,true);
    private static Image DecodeImage(Texture2D t,string here,bool onlyPng=false)
    {
        string p=t.ResourcePath;
        string ext=Path.GetExtension(p).ToLowerInvariant();
        if(!p.StartsWith("res://",StringComparison.Ordinal)||ext is not (".png" or ".jpg" or ".jpeg" or ".webp")||onlyPng&&ext!=".png")
            throw new InvalidDataException($"{here}: texture must be an external PNG, JPEG or WebP: {p}");
        // CPU decode via Godot. The narrow profile does not reproduce arbitrary texture import transformations.
        using var options=new ConfigFile();
        if(options.Load(p+".import")!=Error.Ok || options.GetValue("remap","importer","").AsString()!="texture")
            throw new InvalidDataException($"{here}: missing texture import metadata for {p}");
        foreach(var (key,expected) in TextureImportProfile)
            if(options.GetValue("params",key).ToString()!=expected)
                throw new InvalidDataException($"{here}: unsupported import setting {p}:{key}");
        var image=new Image();
        byte[] data=Godot.FileAccess.GetFileAsBytes(p);
        var err=ext switch {".png"=>image.LoadPngFromBuffer(data),".webp"=>image.LoadWebpFromBuffer(data),_=>image.LoadJpgFromBuffer(data)};
        if(err!=Error.Ok || image.IsEmpty() || image.GetWidth()!=t.GetWidth() || image.GetHeight()!=t.GetHeight())
        {
            image.Dispose();
            throw new InvalidDataException($"{here}: unsupported imported texture dimensions: {p}");
        }
        return image;
    }
    private string StoreTexture(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        byte[] pixels=image.GetData();
        byte[] rgba=new byte[8+pixels.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rgba,image.GetWidth());
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rgba.AsSpan(4),image.GetHeight());
        pixels.CopyTo(rgba,8);
        string name=Convert.ToHexString(SHA256.HashData(rgba)).ToLowerInvariant()+".rgba";
        string d=Path.Combine(_out,"textures"); Directory.CreateDirectory(d);
        File.WriteAllBytes(Path.Combine(d,name),rgba);
        return name;
    }
    private LabelRecord ReadLabel(Label l,string here)
    {
        if((int)l.VerticalAlignment is <0 or >2)
            throw new InvalidDataException($"{here}: unsupported vertical alignment");
        return Caption(l,here,l.Text,(int)l.HorizontalAlignment) with {
            Spacing=l.GetThemeConstant("line_spacing"),Wrap=(int)l.AutowrapMode,Vertical=(int)l.VerticalAlignment,
            ClipText=l.ClipText,Overrun=(int)l.TextOverrunBehavior,MaxLines=l.MaxLinesVisible,
            Settings=l.LabelSettings is {} a ? new(a.Font is {} face?SaveFontAsset(face,here,out _):null,a.Font?.ResourcePath,
                a.FontSize,a.LineSpacing,Rgba(a.FontColor),a.OutlineSize,Rgba(a.OutlineColor),a.ShadowSize,a.ShadowOffset.X,a.ShadowOffset.Y,Rgba(a.ShadowColor)):null
        };
    }
    private static bool CommonUiProperty(Control c,string key,Variant value) =>
        (c is ColorRect&&key=="color") ||
        (c is TextureRect&&key is "texture" or "expand_mode" or "stretch_mode" or "flip_h" or "flip_v") ||
        key is "theme" or "theme_type_variation" or "tooltip_text" or "mouse_default_cursor_shape" || IsThemeOverride(key) ||
        (c is LineEdit&&key is "text" or "placeholder_text" or "editable" or "select_all_on_focus" or "max_length" or "context_menu_enabled" or "clear_button_enabled" or "alignment" or "keep_editing_on_text_submit") ||
        (c is TabContainer&&(key is "current_tab" or "tabs_visible" or "tabs_position" or "use_hidden_tabs_for_min_size"||
            key.Split('/',2) is [var tabKey,"title" or "hidden" or "disabled"]&&
            tabKey.StartsWith("tab_",StringComparison.Ordinal)&&int.TryParse(tabKey.AsSpan(4),out int tabIndex)&&tabIndex>=0)) ||
        (c is Tree&&key is "columns" or "hide_root" or "column_titles_visible" or "select_mode") ||
        (c is HFlowContainer&&key=="alignment") ||
        (c is SpinBox&&key is "prefix" or "suffix" or "editable" or "select_all_on_focus" or "update_on_text_changed" or "custom_arrow_step" or "alignment") ||
        (c is OptionButton&&(key is "selected" or "allow_reselect" or "fit_to_longest_item" or "item_count"||
            key.StartsWith("popup/item_",StringComparison.Ordinal)&&key.Split('/',3) is [_,_,var option]&&option is "text" or "id" or "disabled" or "separator" or "icon")) ||
        (c is TextureButton&&key is "texture_normal" or "texture_pressed" or "texture_hover" or "texture_disabled" or "texture_focused" or "stretch_mode" or "ignore_texture_size" or "flip_h" or "flip_v") ||
        (c is RichTextLabel&&key is "text" or "bbcode_enabled" or "fit_content" or "scroll_active" or "scroll_following" or "autowrap_mode" or "selection_enabled" or "visible_characters" or "visible_characters_behavior" or "horizontal_alignment") ||
        (c is MarginContainer&&key is "theme_override_constants/margin_left" or "theme_override_constants/margin_top" or
            "theme_override_constants/margin_right" or "theme_override_constants/margin_bottom") ||
        (c is CenterContainer&&key=="use_top_left") ||
        (c is GridContainer&&key is "columns" or "theme_override_constants/h_separation" or "theme_override_constants/v_separation") ||
        (c is BaseButton&&key is "disabled" or "toggle_mode" or "button_pressed" or "action_mode") ||
        (c is Button&&key is "text" or "alignment" or "flat" or "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or "theme_override_colors/font_color") ||
        (c is Godot.Range&&key is "min_value" or "max_value" or "step" or "page" or "value" or "rounded" or "allow_greater" or "allow_lesser") ||
        (c is Slider&&key is "editable" or "scrollable" or "ticks" or "ticks_on_borders" or "ticks_position" or "theme_override_constants/center_grabber") ||
        (c is ProgressBar&&key is "fill_mode" or "show_percentage" or "indeterminate" or "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or "theme_override_colors/font_color") ||
        (c is ScrollContainer&&key is "scroll_horizontal" or "scroll_vertical" or "follow_focus" or
            "horizontal_scroll_mode" or "vertical_scroll_mode" or "scroll_horizontal_by_default" or
            "scroll_horizontal_custom_step" or "scroll_vertical_custom_step") ||
        key=="mouse_force_pass_scroll_events" ||
        (key=="clip_contents"&&(c is not ScrollContainer||value.AsBool()));
        private static bool IsThemeOverride(string key)=>key.StartsWith("theme_override_",StringComparison.Ordinal)&&
        key.Split('/',2) is [var prefix,var name]&&name.Length>0&&prefix is "theme_override_colors" or "theme_override_constants" or "theme_override_fonts" or "theme_override_font_sizes" or "theme_override_styles" or "theme_override_icons";
    private ThemeRecord? ReadProjectTheme()
    {
        string path=ProjectSettings.GetSetting("gui/theme/custom").AsString();
        if(path.Length==0)return null;
        return ReadTheme(ResourceLoader.Load<Theme>(path)??throw new InvalidDataException("project.godot: cannot load custom Theme "+path),path);
    }
    private ThemeRecord ReadTheme(Theme theme,string here)
    {
        var items=new List<ThemeItem>();
        var variations=new List<ThemeVariationRecord>();
        foreach(var type in theme.GetTypeList())
        {
            var baseType=theme.GetTypeVariationBase(type).ToString();
            if(baseType.Length>0)variations.Add(new(type,baseType));
            items.AddRange(theme.GetColorList(type).Select(n=>new ThemeItem(type,n,"color",Color:Rgba(theme.GetColor(n,type)))));
            items.AddRange(theme.GetConstantList(type).Select(n=>new ThemeItem(type,n,"constant",theme.GetConstant(n,type))));
            items.AddRange(theme.GetFontSizeList(type).Select(n=>new ThemeItem(type,n,"size",theme.GetFontSize(n,type))));
            items.AddRange(theme.GetFontList(type).Select(n=>{var f=theme.GetFont(n,type);return new ThemeItem(type,n,"font",Asset:SaveFontAsset(f,here,out _),Path:f.ResourcePath);}));
            items.AddRange(theme.GetStyleboxList(type).Select(n=>new ThemeItem(type,n,"style",Style:ReadStyle(theme.GetStylebox(n,type),here))));
            items.AddRange(theme.GetIconList(type).Select(n=>new ThemeItem(type,n,"icon",Asset:Asset(theme.GetIcon(n,type),here))));
        }
        var basis=theme.DefaultFont;
        return new(basis is null?null:SaveFontAsset(basis,here,out _),basis?.ResourcePath,theme.DefaultFontSize,items.ToArray(),
            variations.Count==0?null:variations.ToArray());
    }
    private ThemeItem[] ReadOverrides(Control c,string here)
    {
        var items=new List<ThemeItem>();
        foreach(var metadata in c.GetPropertyList())
        {
            var key=metadata["name"].AsString();
            if(!IsThemeOverride(key))continue;
            string n=key.Split('/',2)[1];
            if(c.HasThemeColorOverride(n)&&key.StartsWith("theme_override_colors/"))items.Add(new("",n,"color",Color:Rgba(c.GetThemeColor(n))));
            if(c.HasThemeConstantOverride(n)&&key.StartsWith("theme_override_constants/"))items.Add(new("",n,"constant",c.GetThemeConstant(n)));
            if(c.HasThemeFontSizeOverride(n)&&key.StartsWith("theme_override_font_sizes/"))items.Add(new("",n,"size",c.GetThemeFontSize(n)));
            if(c.HasThemeFontOverride(n)&&key.StartsWith("theme_override_fonts/"))
            {var f=c.GetThemeFont(n);items.Add(new("",n,"font",Asset:SaveFontAsset(f,here,out _),Path:f.ResourcePath));}
            if(c.HasThemeIconOverride(n)&&key.StartsWith("theme_override_icons/"))
                items.Add(new("",n,"icon",Asset:Asset(c.GetThemeIcon(n),here)));
            if(c.HasThemeStyleboxOverride(n)&&key.StartsWith("theme_override_styles/"))items.Add(new("",n,"style",Style:ReadStyle(c.GetThemeStylebox(n),here)));
        }
        return items.ToArray();
    }
    private StyleRecord ReadStyle(StyleBox s,string here)
    {
        float[] margins=[s.ContentMarginLeft,s.ContentMarginTop,s.ContentMarginRight,s.ContentMarginBottom];
        return s switch
        {
            StyleBoxFlat f=>new("flat",margins,Rgba(f.BgColor),Rgba(f.BorderColor),
                [f.BorderWidthLeft,f.BorderWidthTop,f.BorderWidthRight,f.BorderWidthBottom],
                [f.CornerRadiusTopLeft,f.CornerRadiusTopRight,f.CornerRadiusBottomRight,f.CornerRadiusBottomLeft],
                [f.ExpandMarginLeft,f.ExpandMarginTop,f.ExpandMarginRight,f.ExpandMarginBottom],f.DrawCenter,
                ShadowSize:f.ShadowSize,ShadowColor:Rgba(f.ShadowColor),ShadowOffset:[f.ShadowOffset.X,f.ShadowOffset.Y]),
            StyleBoxTexture t=>new("texture",margins,Rgba(t.ModulateColor),Expand:[t.ExpandMarginLeft,t.ExpandMarginTop,t.ExpandMarginRight,t.ExpandMarginBottom],
                Center:t.DrawCenter,Texture:Asset(t.Texture,here),Region:[t.RegionRect.Position.X,t.RegionRect.Position.Y,t.RegionRect.Size.X,t.RegionRect.Size.Y],
                TextureMargins:[t.TextureMarginLeft,t.TextureMarginTop,t.TextureMarginRight,t.TextureMarginBottom],H:(int)t.AxisStretchHorizontal,V:(int)t.AxisStretchVertical),
            StyleBoxEmpty=>new("empty",margins),
            _=>throw new InvalidDataException($"{here}: unsupported stylebox {s.GetClass()}")
        };
    }
    private static float[] Rgba(Color c)=>[c.R,c.G,c.B,c.A];
    private ProjectFontRecord? ReadProjectFont()
    {
        const string here="project.godot:gui/theme/custom_font";
        string path=ProjectSettings.GetSetting("gui/theme/custom_font").AsString();
        if(path.Length==0)return null;
        if(!path.StartsWith("res://",StringComparison.Ordinal))
            throw new InvalidDataException($"{here}: expected a project resource");
        var font=ResourceLoader.Load<Font>(path)??throw new InvalidDataException($"{here}: cannot load {path}");
        string key=SaveFontAsset(font,here,out string basePath);
        // Preserve the official logical metrics even when the raster backend scales to a different pixel density.
        return new(path,basePath,key,font is FontVariation,
            Enumerable.Range(6,123).Select(font.GetAscent).ToArray(),
            Enumerable.Range(6,123).Select(font.GetDescent).ToArray());
    }
    private static Font PlainFont(Font font,string here)
    {
        if(font is not FontVariation v)return font;
        if(v.BaseFont is not FontFile||v.Fallbacks.Count!=0||v.VariationOpentype.Count!=0||
            v.VariationFaceIndex!=0||v.VariationEmbolden!=0||v.VariationTransform!=Transform2D.Identity||
            v.OpentypeFeatures.Count!=0||v.SpacingGlyph!=0||v.SpacingSpace!=0||v.SpacingTop!=0||
            v.SpacingBottom!=0||v.BaselineOffset!=0||v.PaletteIndex!=0||v.PaletteCustomColors.Length!=0)
            throw new InvalidDataException($"{here}: only an unmodified FontVariation over a FontFile is supported");
        return v.BaseFont;
    }
    private string SaveFontAsset(Font source,string here,out string path)
    {
        Font font=PlainFont(source,here);
        path=font.ResourcePath;
        string ext=Path.GetExtension(path).ToLowerInvariant();
        byte[] bytes=path.StartsWith("res://",StringComparison.Ordinal)&&ext is ".ttf" or ".otf"
            ?Godot.FileAccess.GetFileAsBytes(path):font is FontFile raw?raw.Data:[];
        if(bytes.Length==0)throw new InvalidDataException($"{here}: expected a TTF or OTF font");
        string sha=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string dir=Path.Combine(_out,"fonts"); Directory.CreateDirectory(dir);
        bool builtIn=path.Length==0;
        if(builtIn)
        {
            // The pinned official Godot build embeds Open Sans Semibold as WOFF2.
            if(sha!="55809808749613ed9ef9ad4f61424a14d2aa265d74369ad43403b9761aa6bac4")
                throw new InvalidDataException($"{here}: unknown built-in font; use an explicit external TTF or OTF");
            string license=Path.Combine(dir,"OpenSans-OFL.txt");
            if(!File.Exists(license))
            {
                using var notice=typeof(Export).Assembly.GetManifestResourceStream("NetDot2D.OpenSansOFL")
                    ??throw new InvalidDataException("missing Open Sans font license");
                using var file=File.Create(license);
                notice.CopyTo(file);
            }
        }
        else if(!path.StartsWith("res://",StringComparison.Ordinal)||ext is not (".ttf" or ".otf"))
            throw new InvalidDataException($"{here}: use an explicit external TTF or OTF");
        string key=sha+(builtIn?".woff2":ext);
        string output=Path.Combine(dir,key);
        if(!File.Exists(output))File.WriteAllBytes(output,bytes);
        return key;
    }
    private LabelRecord Caption(Control c,string here,string text,int alignment)
    {
        Font font=c.GetThemeFont("font");
        int px=c.GetThemeFontSize("font_size");
        if(px is <6 or >128||alignment is <0 or >2)
            throw new InvalidDataException($"{here}: caption needs a TTF font at 6–128 px");
        string key=SaveFontAsset(font,here,out _);
        return new(text,key,px,0,0,alignment,1,Rgba(c.GetThemeColor("font_color")),font.ResourcePath,
            font.GetInstanceId()==ThemeDB.GetDefaultTheme().DefaultFont.GetInstanceId());
    }
    private UiRecord ReadUi(Control c,string here)
    {
        Vector2 minimum=c is BoxContainer or PanelContainer or MarginContainer or CenterContainer or GridContainer or ScrollContainer or TextureRect or TabContainer or HFlowContainer or ProgressBar {ShowPercentage:false}
            ?c.CustomMinimumSize:c.GetCombinedMinimumSize();
        CommonUiRecord? common=null;
        switch(c)
        {
            case ColorRect color:
                common=new(Color:Rgba(color.Color));break;
            case ScrollContainer scroll:
                var defaultScroll=ThemeDB.GetDefaultTheme();
                common=new(Scroll:new(scroll.ScrollHorizontal,scroll.ScrollVertical,(int)scroll.HorizontalScrollMode,(int)scroll.VerticalScrollMode,
                    scroll.FollowFocus,scroll.ScrollHorizontalByDefault,
                    DefaultScrollThickness(defaultScroll,false),DefaultScrollThickness(defaultScroll,true),
                    defaultScroll.GetConstant("scrollbar_h_separation","ScrollContainer"),
                    defaultScroll.GetConstant("scrollbar_v_separation","ScrollContainer"),
                    scroll.ScrollHorizontalCustomStep,scroll.ScrollVerticalCustomStep));break;
            case PanelContainer:
                var style=ThemeDB.GetDefaultTheme().GetStylebox("panel","PanelContainer");
                common=new(Panel:new(Rgba(style is StyleBoxFlat panelStyle?panelStyle.BgColor:Colors.Transparent),
                    new[]{Side.Left,Side.Top,Side.Right,Side.Bottom}.Select(style.GetMargin).ToArray()));break;
            case Panel:
                common=new(Color:Rgba(ThemeDB.GetDefaultTheme().GetStylebox("panel","Panel") is StyleBoxFlat flat?flat.BgColor:Colors.Transparent));break;
            case TextureButton picture:
                common=new(Button:new("",0,false,picture.Disabled,picture.ToggleMode,picture.ButtonPressed,(int)picture.ActionMode),
                    TextureButton:new(Asset(picture.TextureNormal,here),Asset(picture.TexturePressed,here),Asset(picture.TextureHover,here),
                        Asset(picture.TextureDisabled,here),Asset(picture.TextureFocused,here),(int)picture.StretchMode,picture.IgnoreTextureSize,picture.FlipH,picture.FlipV));break;
            case RichTextLabel rich:
                var font=rich.GetThemeFont("normal_font");
                common=new(RichText:new(rich.Text,rich.BbcodeEnabled,rich.FitContent,rich.ScrollActive,rich.ScrollFollowing,(int)rich.AutowrapMode,
                    rich.SelectionEnabled,rich.VisibleCharacters,(int)rich.VisibleCharactersBehavior,(int)rich.HorizontalAlignment),
                    Caption:new("",SaveFontAsset(font,here,out _),rich.GetThemeFontSize("normal_font_size"),0,0,0,0,Rgba(rich.GetThemeColor("default_color")),font.ResourcePath));break;
            case TextureRect image:
                if((int)image.ExpandMode is <0 or >1||(int)image.StretchMode is <0 or 1 or >6)
                    throw new InvalidDataException($"{here}: unsupported TextureRect expand/stretch mode");
                common=new(Image:new(image.Texture is ViewportTexture?null:Asset(image.Texture,here),(int)image.ExpandMode,(int)image.StretchMode,image.FlipH,image.FlipV));break;
            case MarginContainer:
                var defaults=ThemeDB.GetDefaultTheme();
                common=new(Container:new(Margins:new[]{"margin_left","margin_top","margin_right","margin_bottom"}
                    .Select(p=>defaults.GetConstant(p,"MarginContainer")).ToArray()));break;
            case CenterContainer center:
                common=new(Container:new(TopLeft:center.UseTopLeft));break;
            case GridContainer grid:
                var gridDefaults=ThemeDB.GetDefaultTheme();
                common=new(Container:new(Columns:grid.Columns,HSeparation:gridDefaults.GetConstant("h_separation","GridContainer"),
                    VSeparation:gridDefaults.GetConstant("v_separation","GridContainer")));break;
            case LineEdit line:
                common=new(LineEdit:new(line.Text,line.PlaceholderText,line.Editable,line.SelectAllOnFocus,line.MaxLength,line.ContextMenuEnabled,
                    line.ClearButtonEnabled,(int)line.Alignment,line.KeepEditingOnTextSubmit),
                    Caption:Caption(line,here,"",(int)line.Alignment));break;
            case Tree tree:
                common=new(Tree:new(tree.Columns,tree.HideRoot,tree.ColumnTitlesVisible,(int)tree.SelectMode),
                    Caption:Caption(tree,here,"",0));break;
            case TabContainer tabs:
                common=new(Tab:new(tabs.CurrentTab,tabs.TabsVisible,tabs.UseHiddenTabsForMinSize,
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.GetTabTitle).ToArray(),
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.IsTabDisabled).ToArray(),
                    Enumerable.Range(0,tabs.GetTabCount()).Select(tabs.IsTabHidden).ToArray(),(int)tabs.TabsPosition));break;
            case HFlowContainer flow:
                common=new(FlowAlignment:(int)flow.Alignment);break;
            case SpinBox spin:
                // Read 4.7 projects with the RC2 compatibility properties for serialized prefix/suffix.
#pragma warning disable CS0618
                common=new(Range:ReadRange(spin),Spin:new(spin.Prefix,spin.Suffix,spin.Editable,spin.SelectAllOnFocus,spin.UpdateOnTextChanged,
                    spin.CustomArrowStep,(int)spin.Alignment));break;
#pragma warning restore CS0618
            case OptionButton options:
                common=new(Button:new(options.Text,(int)options.Alignment,options.Flat,options.Disabled,options.ToggleMode,options.ButtonPressed,(int)options.ActionMode),
                    Option:new(options.Selected,options.AllowReselect,options.FitToLongestItem,
                        Enumerable.Range(0,options.ItemCount).Select(i=>new OptionItem(options.GetItemText(i),options.GetItemId(i),
                            options.IsItemDisabled(i),options.IsItemSeparator(i),Asset(options.GetItemIcon(i),here))).ToArray()));break;
            case Button button:
                // Keep the previous text-free, dependency-free path for empty ordinary buttons.
                common=new(Button:new(button.Text,(int)button.Alignment,button.Flat,button.Disabled,button.ToggleMode,button.ButtonPressed,(int)button.ActionMode),
                    Caption:button.Text.Length==0&&!button.HasThemeFontOverride("font")?null:Caption(button,here,button.Text,(int)button.Alignment));break;
            case Slider slider:
                var icon=slider.GetThemeIcon("grabber");
                common=new(Range:ReadRange(slider) with {Editable=slider.Editable,Scrollable=slider.Scrollable,Ticks=slider.TickCount,TicksOnBorders=slider.TicksOnBorders,TicksPosition=(int)slider.TicksPosition,
                    CenterGrabber=slider.GetThemeConstant("center_grabber")!=0,Grabber=slider is VSlider?icon.GetHeight():icon.GetWidth()});
                break;
            case ProgressBar bar:
                common=new(Range:ReadRange(bar) with {Percentage=bar.ShowPercentage,Fill=(int)bar.FillMode,Indeterminate=bar.Indeterminate},
                    Caption:bar.ShowPercentage&&!bar.Indeterminate?Caption(bar,here,"",1):null);break;
        }
        var overrides=ReadOverrides(c,here);
        if(c.Theme is not null||overrides.Length>0)common=(common??new()) with {Theme=c.Theme is {} ownTheme?ReadTheme(ownTheme,here):null,Overrides=overrides};
        return new([c.AnchorLeft,c.AnchorTop,c.AnchorRight,c.AnchorBottom],
            [c.OffsetLeft,c.OffsetTop,c.OffsetRight,c.OffsetBottom],minimum.X,minimum.Y,
            (int)c.SizeFlagsHorizontal,(int)c.SizeFlagsVertical,c.SizeFlagsStretchRatio,(int)c.FocusMode,
            c is BoxContainer b ? ThemeDB.GetDefaultTheme().GetConstant("separation",b.GetClass()) : 0,c.Visible,(int)c.MouseFilter,common,c.ClipContents,c.MouseForcePassScrollEvents,(int)c.GrowHorizontal,(int)c.GrowVertical,c is BoxContainer box?(int)box.Alignment:0,
            c.Rotation,c.Scale.X,c.Scale.Y,c.PivotOffset.X,c.PivotOffset.Y,c.ThemeTypeVariation.ToString(),c.TooltipText,(int)c.MouseDefaultCursorShape);
    }
    private static float DefaultScrollThickness(Theme theme,bool vertical)
    {
        string type=vertical?"VScrollBar":"HScrollBar";
        var size=theme.GetStylebox("scroll",type).GetMinimumSize();
        int a=theme.GetConstant(vertical?"padding_left":"padding_top",type);
        int b=theme.GetConstant(vertical?"padding_right":"padding_bottom",type);
        var icon=theme.GetIcon("increment",type);
        return MathF.Max(vertical?size.X:size.Y,vertical?icon.GetWidth():icon.GetHeight())+Math.Max(0,a)+Math.Max(0,b);
    }
    private static RangeUiRecord ReadRange(Godot.Range r)=>new(r.MinValue,r.MaxValue,r.Step,r.Page,r.Value,r.Rounded,r.AllowGreater,r.AllowLesser);
    private static AudioBusRecord[]? ReadAudioBuses()
    {
        var buses=new AudioBusRecord[AudioServer.BusCount];
        for(int i=0;i<buses.Length;i++)
        {
            if(i>0&&AudioServer.GetBusSend(i)!="Master"||AudioServer.GetBusEffectCount(i)!=0||AudioServer.IsBusSolo(i))
                throw new InvalidDataException("audio layout supports direct-to-Master buses without solo or effects");
            float db=AudioServer.GetBusVolumeDb(i);
            if(!float.IsFinite(db))throw new InvalidDataException("non-finite audio bus gain");
            buses[i]=new(AudioServer.GetBusName(i).ToString(),db,AudioServer.IsBusMute(i));
        }
        return buses is [{Name:"Master",VolumeDb:0,Muted:false}]?null:buses;
    }
    private AudioRecord ReadAudio(AudioStreamPlayer a,string here)
    {
        var s=a.Stream;
        string bus=a.Bus.ToString();
        if(s is null)return new(null,null,0,0,false,0,0,0,a.VolumeDb,bus);
        if(s is AudioStreamPolyphonic poly)
            return new(null,null,0,0,false,0,0,0,a.VolumeDb,bus,poly.Polyphony);
        if(s is AudioStreamMP3 mp3)
        {
            if(mp3.Loop&&mp3.BeatCount!=0)throw new InvalidDataException($"{here}: MP3 beat-based loops are not supported");
            return new(AudioFile(mp3.Data,"mp3"),"mp3",0,0,mp3.Loop,0,0,mp3.LoopOffset,a.VolumeDb,bus);
        }
        if(s is AudioStreamWav wav)
        {
            if(wav.Format==AudioStreamWav.FormatEnum.Format16Bits)return Wav(wav,here,a.VolumeDb,bus);
            string path=wav.ResourcePath;
            if(path.StartsWith("res://")&&path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))
            {
                using var cfg=new ConfigFile();
                if(cfg.Load(path+".import")==Error.Ok)
                {
                    var options=new Godot.Collections.Dictionary();
                    foreach(string key in cfg.GetSectionKeys("params"))options[key]=cfg.GetValue("params",key);
                    options["compress/mode"]=0;
                    using var pcm=AudioStreamWav.LoadFromBuffer(Godot.FileAccess.GetFileAsBytes(path),options);
                    if(pcm is not null)return Wav(pcm,here,a.VolumeDb,bus);
                }
            }
        }
        if(s is AudioStreamOggVorbis ogg && ogg.ResourcePath.StartsWith("res://") &&
            ogg.ResourcePath.EndsWith(".ogg",StringComparison.OrdinalIgnoreCase))
            return new(AudioFile(Godot.FileAccess.GetFileAsBytes(ogg.ResourcePath),"ogg"),"ogg",0,0,
                       ogg.Loop,0,0,ogg.LoopOffset,a.VolumeDb,bus);
        throw new InvalidDataException($"{here}: unsupported audio stream type");
    }
    private AudioRecord Wav(AudioStreamWav wav,string here,float volume,string bus)
    {
        if(wav.Format!=AudioStreamWav.FormatEnum.Format16Bits ||
            wav.LoopMode is not (AudioStreamWav.LoopModeEnum.Disabled or AudioStreamWav.LoopModeEnum.Forward))
            throw new InvalidDataException($"{here}: only PCM16 and forward WAV loops are supported");
        return new(AudioFile(wav.Data,"pcm16"),"pcm16",wav.MixRate,wav.Stereo?2:1,
                   wav.LoopMode==AudioStreamWav.LoopModeEnum.Forward,wav.LoopBegin,wav.LoopEnd,0,volume,bus);
    }
    private string AudioFile(byte[] bytes,string ext)
    {
        if(bytes.Length==0)throw new InvalidDataException("empty audio asset");
        string name=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+"."+ext;
        string dir=Path.Combine(_out,"audio");Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,name),bytes);return name;
    }
    private MaterialRecord? ReadMaterial(CanvasItem s,string here)
    {
        if(s.Material is null)return null;
        if(s.Material is not ShaderMaterial {Shader:{} shader} mat)
            throw new InvalidDataException($"{here}: only external ShaderMaterial on canvas items is supported");
        string path=shader.ResourcePath;
        string key=WriteShader(shader,path,here);
        var values=new Dictionary<string,float>(StringComparer.Ordinal);
        var vectors=new Dictionary<string,float[]>(StringComparer.Ordinal);
        var samplers=new Dictionary<string,string>(StringComparer.Ordinal);
        var ints=new Dictionary<string,int>(StringComparer.Ordinal);
        var bools=new Dictionary<string,bool>(StringComparer.Ordinal);
        foreach(var item in shader.GetShaderUniformList())
        {
            var u=item.AsGodotDictionary();
            var name=u["name"].AsString();
            var value=mat.GetShaderParameter(name);
            switch(value.VariantType)
            {
                case Variant.Type.Nil:break;
                case Variant.Type.Float:values[name]=(float)value.AsDouble();break;
                case Variant.Type.Int:ints[name]=checked((int)value.AsInt64());break;
                case Variant.Type.Bool:bools[name]=value.AsBool();break;
                case Variant.Type.Vector2:var v2=value.AsVector2();vectors[name]=[v2.X,v2.Y];break;
                case Variant.Type.Vector3:var v3=value.AsVector3();vectors[name]=[v3.X,v3.Y,v3.Z];break;
                case Variant.Type.Vector4:var v4=value.AsVector4();vectors[name]=[v4.X,v4.Y,v4.Z,v4.W];break;
                case Variant.Type.Color:var c=value.AsColor();vectors[name]=[c.R,c.G,c.B,c.A];break;
                case Variant.Type.Object when value.AsGodotObject() is Texture2D tex and not AtlasTexture:
                    samplers[name]=Asset(tex,here+":"+name)!;
                    break;
                default:throw new InvalidDataException($"{here}:{path}: unsupported shader uniform {name}");
            }
        }
        return new(key,values,path,vectors.Count==0?null:vectors,samplers.Count==0?null:samplers,ints.Count==0?null:ints,bools.Count==0?null:bools);
    }
    private string WriteShader(Shader shader,string path,string here)
    {
        if(!PackResourcePath.IsShader(path))throw new InvalidDataException($"{here}: shader must be an external .gdshader");
        if(_shaders.TryGetValue(path,out var existing))return existing;
        foreach(var item in shader.GetShaderUniformList())
        {
            var uniform=item.AsGodotDictionary();
            if((Variant.Type)uniform["type"].AsInt64() is not (Variant.Type.Float or Variant.Type.Int or Variant.Type.Bool or Variant.Type.Vector2 or Variant.Type.Vector3 or Variant.Type.Vector4 or Variant.Type.Color or Variant.Type.Object))
                throw new InvalidDataException($"{here}:{path}: unsupported uniform {uniform["name"].AsString()}");
        }
        byte[] src=Godot.FileAccess.GetFileAsBytes(path);
        if(src.Length==0)throw new InvalidDataException($"{here}: empty shader {path}");
        string key=Convert.ToHexString(SHA256.HashData(src)).ToLowerInvariant();
        string dir=Path.Combine(_out,"shader-source");Directory.CreateDirectory(dir);
        if(!File.Exists(Path.Combine(dir,key+".gdshader")))
        {
            File.WriteAllBytes(Path.Combine(dir,key+".gdshader"),src);
            File.WriteAllText(Path.Combine(dir,key+".path"),path);
        }
        _shaders.Add(path,key);
        return key;
    }
    private static readonly (string,string)[] TextureImportProfile = [
        ("compress/mode","0"), ("compress/normal_map","0"), ("compress/channel_pack","0"),
        ("mipmaps/generate","false"), ("roughness/mode","0"), ("process/premult_alpha","false"),
        ("process/normal_map_invert_y","false"), ("process/size_limit","0"),
        ("process/channel_remap/red","0"), ("process/channel_remap/green","1"),
        ("process/channel_remap/blue","2"), ("process/channel_remap/alpha","3")];
    private static readonly (string,string)[] SvgImportProfile = [
        ("editor/scale_with_editor_scale","false"),("editor/convert_colors_with_editor_theme","false"),
        ("process/hdr_as_srgb","false"),("process/hdr_clamp_exposure","false")];
    private static bool IsId(string s)=>s.Length>0 && (char.IsAsciiLetter(s[0])||s[0]=='_') &&
        s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    private void WriteBindings()
    {
        using var writer=File.CreateText(Path.Combine(_out,"Bindings.g.cs"));
        writer.WriteLine("#nullable enable\nusing System.IO;\nusing Godot;\nusing NetDot2D.Pack;\nnamespace NetDot2D.Runtime;\ninternal static class Bindings {\n public static Node Create(NodeRecord r, Assets a) {\n switch(r.Script) {");
        foreach(var (script,fields) in _scripts)
        {
            writer.WriteLine($"case \"{script}\": {{ var n=new global::{string.Join('.',script.Split('.').Select(s=>"@"+s))}();");
            foreach(var (property,kind) in fields)
                writer.WriteLine(kind switch
                {
                    "Number"=>$" n.@{property}=r.Fields[\"{property}\"].Number;",
                    "String"=>$" n.@{property}=r.Fields[\"{property}\"].Text ?? string.Empty;",
                    "NodePath"=>$" n.@{property}=new NodePath(r.Fields[\"{property}\"].Text ?? string.Empty);",
                    "Scene"=>$" n.@{property}=r.Fields[\"{property}\"].Text is {{ }} path{property} ? GD.Load<PackedScene>(path{property})! : null!;",
                    _=>$" n.@{property}=a.Load(r.Fields[\"{property}\"].Asset);"
                });
            writer.WriteLine(" return n; }");
        }
        writer.WriteLine("default: throw new InvalidDataException(r.Name+\": unknown script \"+r.Script);\n }\n }\n}");
        if(_pressedBindings.Count==0)return;
        writer.WriteLine("internal static partial class SceneConnections { static partial void ConnectPacked(BaseButton source, Node dest, string method, ref bool connected) { switch(dest,method) {");
        int binding=0;
        foreach(var (script,method) in _pressedBindings)
        {
            string qualified="global::"+string.Join('.',script.Split('.').Select(s=>"@"+s));
            writer.WriteLine($"case ({qualified} target, \"{method}\"): source.Pressed += () => CallPressed{binding++}(target); connected=true; break;");
        }
        writer.WriteLine("}}");
        binding=0;
        foreach(var (script,method) in _pressedBindings)
        {
            string qualified="global::"+string.Join('.',script.Split('.').Select(s=>"@"+s));
            writer.WriteLine($"[System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Method,Name=\"{method}\")] private static extern void CallPressed{binding++}({qualified} target);");
        }
        writer.WriteLine("}");
    }
}
