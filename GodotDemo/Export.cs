using Godot;
using Slim2D.Pack;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

public partial class Export : Node
{
    private readonly SortedDictionary<string,SortedDictionary<string,string>> _scripts = new(StringComparer.Ordinal);
    private readonly List<NodeRecord> _nodes=[];
    private string _out = "";
    public override void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            if(args.Length<2 || !args[0].StartsWith("res://",StringComparison.Ordinal))
                throw new ArgumentException("Usage: -- res://Main.tscn OUTPUT_DIRECTORY [res://Extra.tscn ...]");
            _out=Path.GetFullPath(args[1]);
            if(Directory.Exists(_out) && Directory.EnumerateFileSystemEntries(_out).Any())
                throw new IOException("Output directory must be empty");
            Directory.CreateDirectory(_out);
            var nodes=ExportScene(args[0]);
            var extra=new SortedDictionary<string,NodeRecord[]>(StringComparer.Ordinal);
            foreach(string path in args.Skip(2))
                if(!extra.TryAdd(path,ExportScene(path)))throw new InvalidDataException($"duplicate scene path {path}");
            var scenes=extra.ToDictionary(c=>c.Key,c=>c.Value,StringComparer.Ordinal);
            var pack=new ScenePack(5,(int)ProjectSettings.GetSetting("display/window/size/viewport_width").AsInt64(),
                (int)ProjectSettings.GetSetting("display/window/size/viewport_height").AsInt64(),nodes,ReadActions(),
                (int)ProjectSettings.GetSetting("physics/common/physics_ticks_per_second").AsInt64(),scenes,ReadCanvas());
            File.WriteAllBytes(Path.Combine(_out,"scene.json"),JsonSerializer.SerializeToUtf8Bytes(pack,PackJson.Default.ScenePack));
            WriteBindings();
            GD.Print($"PACK nodes={nodes.Length} extra_scenes={scenes.Count} scripts={_scripts.Count}");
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
            CheckProperties(scene.GetState(),root,new());_nodes.Clear();Visit(root,-1,path);
            return _nodes.ToArray();
        }
        finally{root.Free();}
    }
    private static CanvasRecord? ReadCanvas()
    {
        const string prefix="display/window/stretch/";
        string mode=ProjectSettings.GetSetting(prefix+"mode").AsString();
        string aspect=ProjectSettings.GetSetting(prefix+"aspect").AsString();
        if(ProjectSettings.GetSetting(prefix+"scale").AsDouble()!=1)
            throw new InvalidDataException($"project.godot:{prefix}scale: only 1 is supported");
        if(mode=="disabled")return null;
        if(mode!="canvas_items"||aspect is not ("keep" or "ignore")||
           ProjectSettings.GetSetting(prefix+"scale_mode").AsString()!="fractional")
            throw new InvalidDataException($"project.godot:{prefix}: only canvas_items with keep or ignore, and fractional scaling, is supported");
        return new(aspect=="keep");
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
        code==(int)Key.Tab || code==(int)Key.Enter || code==(int)Key.Backspace || code==(int)Key.Escape;
    private static void CheckScene(SceneState s,HashSet<ulong> seen)
    {
        if(!seen.Add(s.GetInstanceId()))return;
        if(s.GetConnectionCount()!=0)throw new InvalidDataException($"{s.GetPath()}: editor-wired signals are unsupported; connect from C#");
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
                bool known=n=="script" || node switch
                {
                    TileMapLayer => NodeTransformProperty(n)||n is "tile_set" or "tile_map_data" or "enabled" or "visible" or "rendering_quadrant_size" ||
                        (n is "collision_enabled" or "navigation_enabled" or "occlusion_enabled" && !s.GetNodePropertyValue(i,j).AsBool()),
                    Camera2D => NodeTransformProperty(n)||n is "enabled" or "zoom" or "offset" or "anchor_mode" or "ignore_rotation",
                    AnimatedSprite2D => NodeTransformProperty(n)||n is "sprite_frames" or "animation" or "autoplay" or "frame" or
                        "frame_progress" or "speed_scale" or "centered" or "offset" or "flip_h" or "flip_v" or "visible",
                    Sprite2D => NodeTransformProperty(n)||n is "texture" or "centered" or "material",
                    Node2D => NodeTransformProperty(n),
                    CanvasLayer => n=="layer",
                    AnimationPlayer => n is "root_node" or "libraries" or "autoplay" or "speed_scale" or "callback_mode_process",
                    Godot.Timer => n is "wait_time" or "process_callback" or "one_shot" or "autostart" or "ignore_time_scale",
                    AudioStreamPlayer => n is "stream" or "volume_db",
                    Control => n is "anchor_left" or "anchor_top" or "anchor_right" or "anchor_bottom" or
                        "offset_left" or "offset_top" or "offset_right" or "offset_bottom" or
                        "layout_mode" or "anchors_preset" or "custom_minimum_size" or "focus_mode" or
                        "size_flags_horizontal" or "size_flags_vertical" or "size_flags_stretch_ratio" ||
                        (n=="mouse_filter" && s.GetNodePropertyValue(i,j).AsInt64()==2) ||
                        (node is BoxContainer && n=="theme_override_constants/separation") ||
                        (node is Button && n=="text" && s.GetNodePropertyValue(i,j).AsString()=="") ||
                        (node is Label && n is "text" or "horizontal_alignment" or "vertical_alignment" or "autowrap_mode" or
                          "theme_override_fonts/font" or "theme_override_font_sizes/font_size" or
                          "theme_override_constants/line_spacing" or "theme_override_colors/font_color"),
                    _=>false
                };
                if(!known && node.GetType().GetProperty(n,BindingFlags.Public|BindingFlags.Instance)?.IsDefined(typeof(ExportAttribute),true)!=true)
                    throw new InvalidDataException($"{s.GetPath()}:{path}: unsupported property {n}");
            }
        }
    }
    private static bool NodeTransformProperty(string name)=>name is "position" or "rotation" or "scale" or "skew";
    private void Visit(Node n,int parent,string path)
    {
        string here=$"{path}/{n.Name}";
        string kind=n.GetClass();
        if(kind is not ("Node" or "Node2D" or "TileMapLayer" or "Camera2D" or "Sprite2D" or "AnimatedSprite2D" or "CanvasLayer" or "Button" or "Control" or "HBoxContainer" or "VBoxContainer" or "Label" or "AudioStreamPlayer" or "Timer" or "AnimationPlayer"))
            throw new InvalidDataException($"{here}: unsupported node {kind}");
        if(n is Control && parent>=0 && n.GetParent() is not (CanvasLayer or Control))
            throw new InvalidDataException($"{here}: Control requires a Control or CanvasLayer parent");
        if(n is Node2D && n.GetParent() is Control)
            throw new InvalidDataException($"{here}: Node2D under Control is unsupported");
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
                else if(prop.PropertyType==typeof(Texture2D))
                {
                    fields.Add(prop.Name,new("texture",0,Asset((Texture2D?)v,here)));map.Add(prop.Name,"Texture");
                }
                else throw new InvalidDataException($"{here}:{prop.Name}: unsupported C# export type {prop.PropertyType.Name}");
            }
            _scripts.TryAdd(script,map);
        }
        Vector2 pos = n is Node2D n2 ? n2.Position : n is Button b ? b.Position : Vector2.Zero;
        Vector2 size = n is Button btn ? btn.Size : Vector2.Zero;
        int index=_nodes.Count;
        _nodes.Add(new(parent,n.Name,kind,script,pos.X,pos.Y,size.X,size.Y,n is CanvasLayer layer?layer.Layer:0,
            n is Sprite2D s ? Asset(s.Texture,here) : null,n is Sprite2D {Centered:true},fields,n is Sprite2D sp ? ReadMaterial(sp,here) : null,n is AudioStreamPlayer audio ? ReadAudio(audio,here) : null,n is Control c ? ReadUi(c) : null,n is Label l?ReadLabel(l,here):null,
            n is Node2D transformed?new(transformed.Rotation,transformed.Scale.X,transformed.Scale.Y,transformed.Skew):null,
            n is Camera2D camera?new(camera.Enabled,camera.Zoom.X,camera.Zoom.Y,camera.Offset.X,camera.Offset.Y,(int)camera.AnchorMode,camera.IgnoreRotation):null,
            n is TileMapLayer tiles?ReadTiles(tiles,here):null,
            n is Godot.Timer timer?new(timer.WaitTime,(int)timer.ProcessCallback,timer.OneShot,timer.Autostart,timer.IgnoreTimeScale):null,
            n is AnimatedSprite2D animated?ReadAnimation(animated,here):null,
            n is AnimationPlayer animationPlayer?ReadAnimationPlayer(animationPlayer,here):null));
        foreach(var child in n.GetChildren())Visit(child,index,here);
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
        foreach(var xy in occupied.OrderBy(p=>p.Y).ThenBy(p=>p.X))
        {
            int source=layer.GetCellSourceId(xy),alt=layer.GetCellAlternativeTile(xy);
            var uv=layer.GetCellAtlasCoords(xy);
            var key=(source,uv,alt);
            if(!lookup.TryGetValue(key,out int def))
            {
                string here=$"{path}: cell {xy}";
                if(!map.HasSource(source)||map.GetSource(source) is not TileSetAtlasSource atlas||
                    !atlas.HasTile(uv)||layer.GetCellTileData(xy) is not {} tile)
                    throw new InvalidDataException($"{here}: only atlas tiles are supported");
                var region=atlas.GetTileTextureRegion(uv,0);
                if(atlas.GetTileAnimationFramesCount(uv)!=1||region.Size!=size||
                    tile.TextureOrigin!=Vector2I.Zero||tile.Transpose||layer.IsCellTransposed(xy)||
                    tile.Material is not null||tile.ZIndex!=0||tile.Modulate!=Colors.White)
                    throw new InvalidDataException($"{here}: requires an unanimated cell-sized tile with default origin, material, modulation and Z, without transpose");
                if(!atlases.TryGetValue(source,out var asset))
                {
                    asset=Asset(atlas.Texture,here)??throw new InvalidDataException($"{here}: missing atlas PNG");
                    atlases.Add(source,asset);
                }
                lookup.Add(key,def=defs.Count);
                defs.Add(new(asset,source,uv.X,uv.Y,alt,region.Position.X,region.Position.Y,
                    tile.FlipH!=layer.IsCellFlippedH(xy),tile.FlipV!=layer.IsCellFlippedV(xy)));
            }
            cells.Add(xy.X);cells.Add(xy.Y);cells.Add(def);
        }
        return new(size.X,size.Y,layer.Enabled,layer.Visible,defs.ToArray(),cells.ToArray());
    }
    private static AnimationPlayerRecord ReadAnimationPlayer(AnimationPlayer player,string here)
    {
        var clips=new List<TrackClipRecord>();
        foreach(string name in player.GetAnimationList())
        {
            var animation=player.GetAnimation(name);
            var tracks=new List<ValueTrackRecord>();
            for(int i=0;i<animation.GetTrackCount();i++)
            {
                if(!animation.TrackIsEnabled(i))continue;
                string path=animation.TrackGetPath(i).ToString(),location=$"{here}:{name}:{path}";
                string[] parts=path.Split(':',2);
                string s=parts.Length>1?parts[1]:"";
                string prop=s.Split(':')[0];
                bool isVector=prop is "position" or "global_position" or "scale";
                bool vector=isVector&&s==prop;
                var inter=animation.TrackGetInterpolationType(i);
                if(animation.TrackGetType(i)!=Animation.TrackType.Value||
                    animation.ValueTrackGetUpdateMode(i)!=Animation.UpdateMode.Continuous||
                    inter is not (Animation.InterpolationType.Linear or Animation.InterpolationType.Nearest)||
                    !(isVector&&(s==prop||s==prop+":x"||s==prop+":y")||
                      s is "rotation" or "rotation_degrees" or "skew"))
                    throw new InvalidDataException($"{location}: only continuous Node2D transform tracks with linear or nearest interpolation are supported");
                var keys=new TrackKeyRecord[animation.TrackGetKeyCount(i)];
                for(int k=0;k<keys.Length;k++)
                {
                    var value=animation.TrackGetKeyValue(i,k);
                    if(animation.TrackGetKeyTransition(i,k)!=1||
                       (vector?value.VariantType!=Variant.Type.Vector2:
                         value.VariantType is not (Variant.Type.Float or Variant.Type.Int)))
                        throw new InvalidDataException($"{location}: unsupported key value or transition");
                    Vector2 v=vector?value.AsVector2():new(value.AsSingle(),0);
                    keys[k]=new(animation.TrackGetKeyTime(i,k),v.X,v.Y);
                }
                if((int)animation.LoopMode!=0&&animation.TrackGetInterpolationLoopWrap(i)&&
                    keys.Length>1&&(keys[0].Time!=0||Math.Abs(keys[^1].Time-animation.Length)>0.00001))
                    throw new InvalidDataException($"{location}: wrapped tracks require first and last keys at the clip boundaries");
                tracks.Add(new(parts[0],s,inter==Animation.InterpolationType.Nearest,vector,keys));
            }
            clips.Add(new(name,animation.Length,(int)animation.LoopMode,tracks.ToArray()));
        }
        return new(player.RootNode.ToString(),player.Autoplay,player.SpeedScale,(int)player.CallbackModeProcess,clips.ToArray());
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
        if(t is AtlasTexture atlas)
        {
            if(!frameAtlas)throw new InvalidDataException($"{here}: AtlasTexture is supported only for animation frames");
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
        using var image=DecodePng(t,here);
        return StoreTexture(image);
    }
    private static Image DecodePng(Texture2D t,string here)
    {
        string p=t.ResourcePath;
        if(!p.StartsWith("res://",StringComparison.Ordinal) || !p.EndsWith(".png",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{here}: texture must be external PNG: {p}");
        // CPU decode via Godot. The narrow profile does not reproduce arbitrary texture import transformations.
        using var options=new ConfigFile();
        if(options.Load(p+".import")!=Error.Ok || options.GetValue("remap","importer","").AsString()!="texture")
            throw new InvalidDataException($"{here}: missing texture import metadata for {p}");
        foreach(var (key,expected) in TextureImportProfile)
            if(options.GetValue("params",key).ToString()!=expected)
                throw new InvalidDataException($"{here}: unsupported import setting {p}:{key}");
        var image=new Image();
        if(image.LoadPngFromBuffer(Godot.FileAccess.GetFileAsBytes(p))!=Error.Ok || image.IsEmpty() || image.GetWidth()!=t.GetWidth() || image.GetHeight()!=t.GetHeight())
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
        string path=l.GetThemeFont("font").ResourcePath;
        if(!path.StartsWith("res://",StringComparison.Ordinal)||
           !path.EndsWith(".ttf",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{here}: Label needs an explicit external TTF font");
        int px=l.GetThemeFontSize("font_size");
        if(px is <6 or >128 || (int)l.HorizontalAlignment is <0 or >2 || (int)l.VerticalAlignment is <0 or >2)
            throw new InvalidDataException($"{here}: unsupported font size or alignment");
        byte[] bytes=Godot.FileAccess.GetFileAsBytes(path);
        if(bytes.Length==0)throw new InvalidDataException($"{here}: missing font {path}");
        string key=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+".ttf";
        string dir=Path.Combine(_out,"fonts"); Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,key),bytes);
        var c=l.GetThemeColor("font_color");
        return new(l.Text,key,px,l.GetThemeConstant("line_spacing"),(int)l.AutowrapMode,
            (int)l.HorizontalAlignment,(int)l.VerticalAlignment,[c.R,c.G,c.B,c.A]);
    }
    private static UiRecord ReadUi(Control c)
    {
        Vector2 minimum=c is BoxContainer ? c.CustomMinimumSize : c.GetCombinedMinimumSize();
        return new([c.AnchorLeft,c.AnchorTop,c.AnchorRight,c.AnchorBottom],
            [c.OffsetLeft,c.OffsetTop,c.OffsetRight,c.OffsetBottom],minimum.X,minimum.Y,
            (int)c.SizeFlagsHorizontal,(int)c.SizeFlagsVertical,c.SizeFlagsStretchRatio,(int)c.FocusMode,
            c is BoxContainer b ? b.GetThemeConstant("separation") : 0);
    }
    private AudioRecord ReadAudio(AudioStreamPlayer a,string here)
    {
        var s=a.Stream;
        if(s is null)return new(null,null,0,0,false,0,0,0,a.VolumeDb);
        if(s is AudioStreamWav wav)
        {
            if(wav.Format==AudioStreamWav.FormatEnum.Format16Bits)return Wav(wav,here,a.VolumeDb);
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
                    if(pcm is not null)return Wav(pcm,here,a.VolumeDb);
                }
            }
        }
        if(s is AudioStreamOggVorbis ogg && ogg.ResourcePath.StartsWith("res://") &&
            ogg.ResourcePath.EndsWith(".ogg",StringComparison.OrdinalIgnoreCase))
            return new(AudioFile(Godot.FileAccess.GetFileAsBytes(ogg.ResourcePath),"ogg"),"ogg",0,0,
                       ogg.Loop,0,0,ogg.LoopOffset,a.VolumeDb);
        throw new InvalidDataException($"{here}: only 16-bit PCM WAV and external Ogg Vorbis are supported");
    }
    private AudioRecord Wav(AudioStreamWav wav,string here,float volume)
    {
        if(wav.Format!=AudioStreamWav.FormatEnum.Format16Bits ||
            wav.LoopMode is not (AudioStreamWav.LoopModeEnum.Disabled or AudioStreamWav.LoopModeEnum.Forward))
            throw new InvalidDataException($"{here}: only PCM16 and forward WAV loops are supported");
        return new(AudioFile(wav.Data,"pcm16"),"pcm16",wav.MixRate,wav.Stereo?2:1,
                   wav.LoopMode==AudioStreamWav.LoopModeEnum.Forward,wav.LoopBegin,wav.LoopEnd,0,volume);
    }
    private string AudioFile(byte[] bytes,string ext)
    {
        if(bytes.Length==0)throw new InvalidDataException("empty audio asset");
        string name=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+"."+ext;
        string dir=Path.Combine(_out,"audio");Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,name),bytes);return name;
    }
    private MaterialRecord? ReadMaterial(Sprite2D s,string here)
    {
        if(s.Material is null)return null;
        if(s.Centered || s.Material is not ShaderMaterial {Shader:{} shader} mat)
            throw new InvalidDataException($"{here}: only ShaderMaterial on uncentered Sprite2D is supported");
        string path=shader.ResourcePath;
        if(!path.StartsWith("res://",StringComparison.Ordinal) || !path.EndsWith(".gdshader",StringComparison.Ordinal))
            throw new InvalidDataException($"{here}: shader must be an external .gdshader");
        byte[] src=Godot.FileAccess.GetFileAsBytes(path);
        if(src.Length==0)throw new InvalidDataException($"{here}: empty shader {path}");
        string key=Convert.ToHexString(SHA256.HashData(src)).ToLowerInvariant();
        string dir=Path.Combine(_out,"shader-source"); Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,key+".gdshader"),src);
        File.WriteAllText(Path.Combine(dir,key+".path"),path);
        var values=new Dictionary<string,float>(StringComparer.Ordinal);
        foreach(var item in shader.GetShaderUniformList())
        {
            var u=item.AsGodotDictionary();
            var name=u["name"].AsString();
            if(u["type"].AsInt64()!=(int)Variant.Type.Float)
                throw new InvalidDataException($"{here}:{path}: only float shader uniforms supported: {name}");
            var value=mat.GetShaderParameter(name);
            if(value.VariantType!=Variant.Type.Nil)values[name]=(float)value.AsDouble();
        }
        return new(key,values);
    }
    private static readonly (string,string)[] TextureImportProfile = [
        ("compress/mode","0"), ("compress/normal_map","0"), ("compress/channel_pack","0"),
        ("mipmaps/generate","false"), ("roughness/mode","0"), ("process/premult_alpha","false"),
        ("process/normal_map_invert_y","false"), ("process/size_limit","0"),
        ("process/channel_remap/red","0"), ("process/channel_remap/green","1"),
        ("process/channel_remap/blue","2"), ("process/channel_remap/alpha","3")];
    private static bool IsId(string s)=>s.Length>0 && (char.IsAsciiLetter(s[0])||s[0]=='_') &&
        s.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_');
    private void WriteBindings()
    {
        using var writer=File.CreateText(Path.Combine(_out,"Bindings.g.cs"));
        writer.WriteLine("#nullable enable\nusing System.IO;\nusing Godot;\nusing Slim2D.Pack;\nnamespace Slim2D.Runner;\ninternal static class Bindings {\n public static Node Create(NodeRecord r, Assets a) {\n switch(r.Script) {");
        foreach(var (script,fields) in _scripts)
        {
            writer.WriteLine($"case \"{script}\": {{ var n=new global::{string.Join('.',script.Split('.').Select(s=>"@"+s))}();");
            foreach(var (property,kind) in fields)
                writer.WriteLine(kind=="Number"
                    ? $" n.@{property}=r.Fields[\"{property}\"].Number;"
                    : $" n.@{property}=a.Load(r.Fields[\"{property}\"].Asset);");
            writer.WriteLine(" return n; }");
        }
        writer.WriteLine("default: throw new InvalidDataException(r.Name+\": unknown script \"+r.Script);\n }\n }\n}");
    }
}
