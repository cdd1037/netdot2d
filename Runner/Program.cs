using Godot;
using Slim2D.Pack;
using Slim2D.Runner;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

int split=Array.IndexOf(args,"--");
OS.ConfigureArgs([],split>=0?args[(split+1)..]:[]);
if(split>=0)args=args[..split];
if(args.Length is <1 or >4){Console.Error.WriteLine("Usage: Slim2D.Runner PACK_DIR [OUTPUT_PPM [--ui|--text|--scenes|--size=WxH|MIX_F32] [MIX_F32]] [-- GAME_ARGS]");return 2;}
try
{
    string dir=Path.GetFullPath(args[0]);
    var pack=JsonSerializer.Deserialize(File.ReadAllBytes(Path.Combine(dir,"scene.json")),PackJson.Default.ScenePack)
        ??throw new InvalidDataException("empty pack");
    if(pack.Version!=7 || pack.Nodes.Length==0 || pack.Width is <1 or >4096 || pack.Height is <1 or >4096)
        throw new InvalidDataException("unsupported pack or viewport");
    string? capture=args.Length>=2?Path.GetFullPath(args[1]):null;
    using var frames=new FrameContext();
    using var run=new PlayerHost(pack,dir,capture is null,frames);
    string? mode=args.Length>=3?args[2]:null;
    if(mode?.StartsWith("--size=",StringComparison.Ordinal)==true)
    {
        if(args.Length!=3)throw new ArgumentException("--size expects a capture path and sizes");
        var sizes=mode[7..].Split(',');
        for(int i=0;i<sizes.Length;i++)
        {
            var parts=sizes[i].Split('x');
            if(parts.Length!=2||!int.TryParse(parts[0],out int width)||!int.TryParse(parts[1],out int height)||
                width is <1 or >4096||height is <1 or >4096)
                throw new ArgumentException("--size expects WIDTHxHEIGHT within 1–4096");
            run.Resize(width,height);
            run.Capture(sizes.Length==1?capture!:$"{capture}.{i+1}.ppm");
        }
        return run.ExitCode;
    }
    run.Run(capture,args.Length==4?Path.GetFullPath(args[3]):mode is not (null or "--ui" or "--text" or "--scenes")?Path.GetFullPath(mode):null,mode=="--ui",mode=="--text",mode=="--scenes");
    return run.ExitCode;
}
catch(Exception e) when (e is IOException or ArgumentException or InvalidDataException or JsonException or KeyNotFoundException)
{
    Console.Error.WriteLine(e.Message);return 1;
}

namespace Slim2D.Runner
{
    internal sealed unsafe partial class Assets(nint host,string directory) : IDisposable
    {
        private readonly Dictionary<string,(nint Handle,Texture2D Texture)> _textures=[];
        private readonly Dictionary<string,Texture2D> _namedTextures=new(StringComparer.Ordinal);
        public Texture2D? LoadNamed(IReadOnlyDictionary<string,string>? index,string path)
        {
            if(!_overlayTextureNames.TryGetValue(path,out string? key)&&(index is null||!index.TryGetValue(path,out key)))return null;
            if(_namedTextures.TryGetValue(path,out var cached))return cached;
            var texture=Load(key)??throw new InvalidDataException($"missing texture asset for {path}");
            var named=new Texture2D(texture.Asset,texture.GetWidth(),texture.GetHeight(),path);
            _namedTextures.Add(path,named);
            return named;
        }
        private readonly Dictionary<(string Key,int? Blend),(nint Handle,ShaderDescriptor Desc)> _programs=[];
        public Texture2D? Load(string? key)
        {
            if(key is null)return null;
            if(key.Length!=69||!key.EndsWith(".rgba",StringComparison.Ordinal)||!IsHex(key.AsSpan(0,64)))
                throw new InvalidDataException("invalid texture key");
            if(!_textures.TryGetValue(key,out var t))
            {
                byte[] data=File.ReadAllBytes(_overlayTextureFiles.GetValueOrDefault(key)??Path.Combine(directory,"textures",key));
                if(data.Length<8)throw new InvalidDataException("bad RGBA header");
                int w=BinaryPrimitives.ReadInt32LittleEndian(data),h=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
                if(w is <1 or >4096 || h is <1 or >4096 || data.Length!=8+4*w*h)
                    throw new InvalidDataException("invalid RGBA length");
                t=(CreateTexture(w,h,data.AsSpan(8)),new(key,w,h));
                _textures.Add(key,t);
            }
            return t.Texture;
        }
        public nint CreateTexture(int w,int h,ReadOnlySpan<byte> rgba)
        {
            fixed(byte* p=rgba)
            {
                nint t=Gpu.s2_texture(host,w,h,p);
                return t!=0?t:throw Gpu.Fail("create texture");
            }
        }
        public nint Get(Texture2D t)=>t is ImageTexture image?GetGenerated(image):_textures[t.Asset].Handle;

        public (nint Handle,ShaderDescriptor Desc) Program(string key,int? blend=null)
        {
            if(key is not ("default" or "tiles" or "solid" or "radial") && (key.Length!=64||!IsHex(key)))throw new InvalidDataException("invalid shader key");
            if(_programs.TryGetValue((key,blend),out var p))return p;
            string file=Path.Combine(directory,"programs",key);
            var desc=JsonSerializer.Deserialize(File.ReadAllBytes(file+".json"),PackJson.Default.ShaderDescriptor)
                ??throw new InvalidDataException("missing shader metadata");
            int samplers=desc.SamplerNames?.Length??0;
            if(desc.Blend is <0 or >2||desc.Names.Length>4||desc.Defaults.Length!=desc.Names.Length||
                samplers>4||samplers!=(desc.SamplerLinear?.Length??0)||(samplers>0&&key is ("default" or "tiles" or "solid" or "radial")))
                throw new InvalidDataException("invalid shader metadata");
            var vertex=File.ReadAllBytes(file+".vert.spv");var fragment=File.ReadAllBytes(file+".frag.spv");
            if(!IsSpirv(vertex)||!IsSpirv(fragment))throw new InvalidDataException("invalid SPIR-V header");
            fixed(byte* v=vertex,f=fragment)
            {
                nint h=samplers==0
                    ?Gpu.s2_pipeline_v2(host,v,vertex.Length,f,fragment.Length,blend??desc.Blend,key=="tiles"?1:key=="solid"?2:0)
                    :Gpu.s2_pipeline_v3(host,v,vertex.Length,f,fragment.Length,desc.Blend,0,samplers);
                if(h==0)throw Gpu.Fail($"pipeline {key}");
                _programs.Add((key,blend),p=(h,desc));
            }
            return p;
        }
        private readonly Dictionary<string,Shader> _namedShaders=new(StringComparer.Ordinal);
        public Shader? LoadNamedShader(IReadOnlyDictionary<string,string>? index,string path)
        {
            if(index is null||!index.TryGetValue(path,out string? id))return null;
            return ShaderFor(path,id);
        }
        private Shader ShaderFor(string path,string id)
        {
            if(!PackResourcePath.IsShader(path))throw new InvalidDataException("invalid shader resource path");
            if(_namedShaders.TryGetValue(path,out var shader))
                return shader.ProgramId==id?shader:throw new InvalidDataException($"conflicting shader resource {path}");
            return _namedShaders[path]=CreateShader(path,id);
        }
        private Shader CreateShader(string path,string id)
        {
            var desc=Program(id).Desc;
            return new Shader(path,id,desc.Names,desc.Defaults,desc.VectorNames,desc.VectorKinds,desc.VectorDefaults,desc.SamplerNames,desc.SamplerLinear,desc.CanvasBuiltins,desc.ScreenSampler);
        }
        public ShaderMaterial Material(MaterialRecord meta)
        {
            var material=new ShaderMaterial { Shader=meta.SourcePath is {} path?ShaderFor(path,meta.Shader):CreateShader("",meta.Shader) };
            foreach(var (n,v) in meta.Params)material.SetShaderParameter(n,v);
            if(meta.IntParams is not null)
                foreach(var (n,v) in meta.IntParams)material.SetShaderParameter(n,v);
            if(meta.BoolParams is not null)
                foreach(var (n,v) in meta.BoolParams)material.SetShaderParameter(n,v);
            if(meta.VectorParams is not null)
                foreach(var (name,v) in meta.VectorParams)
                    material.SetShaderParameter(name,v.Length switch
                    {
                        2=>(Variant)new Vector2(v[0],v[1]),
                        3=>(Variant)new Vector3(v[0],v[1],v[2]),
                        4=>(Variant)new Vector4(v[0],v[1],v[2],v[3]),
                        _=>throw new InvalidDataException("invalid packed shader uniform")
                    });
            if(meta.SamplerParams is not null)
                foreach(var (name,key) in meta.SamplerParams)material.SetShaderParameter(name,Load(key));
            return material;
        }
        private static bool IsSpirv(byte[] x)=>x.Length>=20 && x.Length%4==0 &&
            BinaryPrimitives.ReadUInt32LittleEndian(x)==0x07230203;
        private static bool IsHex(ReadOnlySpan<char> s)
        {
            foreach(char c in s)if(!char.IsAsciiHexDigitLower(c))return false;
            return true;
        }
        public void Dispose()
        {
            ClearGenerated();
            foreach(var map in _tileMaps.Values)if(map.Buffer!=0)Gpu.s2_free_tiles(host,map.Buffer);
            foreach(var v in _programs.Values)Gpu.s2_free_pipeline(host,v.Handle);
            foreach(var v in _textures.Values)Gpu.s2_free_texture(host,v.Handle);
        }
    }

    internal sealed unsafe partial class PlayerHost : IDisposable
    {
        private readonly nint _gpu;
        private readonly Assets _assets;
        private readonly nint _white;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TileMapLayer,TileMesh> _tiles=new();
        private Node[] _nodes=[];
        private Node[] _ordered=[];
        private BaseButton? _armed,_keyArmed;
        private UiFocus _focus=null!;
        private readonly ActionState _input;
        private readonly FrameLoop _loop;
        private int _width,_height;
        private readonly int _baseWidth,_baseHeight;
        private readonly CanvasRecord? _canvas;
        private CanvasSurface _surface;
        private SceneTree? _tree;
        private long _sceneRevision=-1;
        public int ExitCode=>_tree?.ExitCode??0;
#if SLIM2D_TEXT
        private TextHost? _text;
#endif
#if SLIM2D_AUDIO
        private AudioHost? _audio;
#endif
        private readonly FrameContext _frames;
        public PlayerHost(ScenePack pack,string directory,bool live,FrameContext frames)
        {
            _frames=frames;
            ProjectSettings.ConfigurePaths(directory,pack.UserData);
            if(pack.Shaders?.Any(entry=>!PackResourcePath.IsShader(entry.Key)||entry.Value is not {Length:64}||!entry.Value.All(char.IsAsciiHexDigitLower))==true)
                throw new InvalidDataException("invalid named shader index");
            if(pack.Textures?.Any(entry=>!PackResourcePath.IsTexture(entry.Key))==true)
                throw new InvalidDataException("invalid res:// texture index");
            _baseWidth=_width=pack.Width;_baseHeight=_height=pack.Height;_canvas=pack.Canvas;
            _surface=CanvasSurface.Fit(_canvas,_baseWidth,_baseHeight,_width,_height);
            _input=new((pack.Actions??[]).Select(a=>new InputAction(a.Name,a.Deadzone,
                a.Bindings.Select(b=>new ActionBinding(b.Kind,b.Code)).ToArray())));
            _loop=new(pack.PhysicsHz);Input.UseState(_input);
            _gpu=Gpu.s2_open(pack.Width,pack.Height,live?1:0);
            if(_gpu==0)throw Gpu.Fail("open");
            _assets=new(_gpu,directory);
            try
            {
                Gpu.s2_pixel_size(_gpu,out int pixelsX,out int pixelsY);
                Resize(pixelsX,pixelsY);
                Console.WriteLine($"GPU {Gpu.String(Gpu.s2_driver(_gpu))}");
                var records=pack.Nodes.Concat((pack.Scenes??new()).Values.SelectMany(n=>n)).ToArray();
                _white=_assets.CreateTexture(1,1,[255,255,255,255]);_assets.Program("default");
#if SLIM2D_AUDIO
                AudioServer.Configure((pack.AudioBuses??[]).Select(b=>(b.Name,b.VolumeDb,b.Muted)));
                if(records.Any(n=>n.Audio is not null))_audio=new AudioHost(directory);
#else
                if(records.Any(n=>n.Audio is not null))throw new InvalidDataException("Audio pack requires the audio build");
#endif
#if SLIM2D_TEXT
                if(pack.ProjectFont is not null||(pack.ProjectTheme is not null||records.Any(r=>r.Label is not null||r.Ui?.Common?.Caption is not null||r.Ui?.Common?.Theme is not null||r.Ui?.Common?.Overrides?.Any(o=>o.Kind=="font")==true)))_text=new TextHost(_gpu,_assets,directory){RasterScale=_surface.TextScale};
#else
                if(pack.ProjectFont is not null||(pack.ProjectTheme is not null||records.Any(r=>r.Label is not null||r.Ui?.Common?.Caption is not null||r.Ui?.Common?.Theme is not null||r.Ui?.Common?.Overrides?.Any(o=>o.Kind=="font")==true)))throw new InvalidDataException("Label pack requires the text build");
#endif
                _tree=new(path=>
                {
                    if(path==pack.EntryScene)return new PackedScene(()=>BuildNodes(pack.Nodes));
                    return pack.Scenes?.TryGetValue(path,out var nodes)==true?new PackedScene(()=>BuildNodes(nodes)):null;
                },path=>_assets.LoadNamed(pack.Textures,path),path=>_assets.LoadNamedShader(pack.Shaders,path)){ViewportSize=_surface.LogicalSize};
                _tree.Root.ContentScaleSize=new(_baseWidth,_baseHeight);
                if(_canvas is {} startCanvas)
                {
                    _tree.Root.ContentScaleMode=Window.ContentScaleModeEnum.CanvasItems;
                    _tree.Root.ContentScaleAspect=startCanvas.Expand?Window.ContentScaleAspectEnum.Expand:
                        startCanvas.KeepAspect?Window.ContentScaleAspectEnum.Keep:Window.ContentScaleAspectEnum.Ignore;
                }
                _tree.Root.ContentScaleChanged+=RecalculateCanvas;
#if SLIM2D_TEXT
                if(pack.ProjectFont is {} font)
                {
                    var (theme,resource)=_text!.BindProjectFont(font);
                    _tree.BindProjectFont(theme,resource);
                }
#endif
#if SLIM2D_AUDIO
                _tree.AudioHostFactory=()=>
                {
                    _audio??=new AudioHost(directory);
                    if(live)_audio.Start();
                    return _audio;
                };
#endif
                if(live)
                {
                    _tree.Root.Backend=new SdlWindow(_gpu,_assets);
                    _tree.ShowNativeFileDialog=new NativeFileDialog(_gpu,_frames).Show;
                }
                Godot.ProjectSettings.ConfigureApplicationVersion(pack.ApplicationVersion);
                if(pack.ProjectTheme is {} presentTheme)_tree.ProjectTheme=BindTheme(presentTheme);
                _animationBank=pack.AnimationLibraries;
                _tooltipDelay=double.IsFinite(pack.TooltipDelay)?Math.Clamp(pack.TooltipDelay,0,10):.5;
                _tree.ResolveAnimationLibrary=path=>_assets.LoadNamedAnimation(_animationBank,path);
                _tree.MountAssetPack=(path,replace)=>_assets.MountModAssetPack(path,replace,pack.Textures,_animationBank);
                _tree.IsPackResource=path=>path==pack.EntryScene||pack.Scenes?.ContainsKey(path)==true||
                    pack.Textures?.ContainsKey(path)==true||pack.Shaders?.ContainsKey(path)==true||_animationBank?.ContainsKey(path)==true||_assets.HasModAsset(path);
                _tree.NodeRemoved+=ReleaseSolidBatch;
                _tree.Root.ForceDragRequested=BeginForcedDrag;
                _tree.Root.HoveredControl=()=>_hovered.LastOrDefault(c=>c.IsInsideTree()&&c.IsVisibleInTree());
                _tree.Root.FocusOwner=()=>_focus?.Focused is { } c&&c.IsInsideTree()&&c.IsVisibleInTree()?c:null;
                _tree.PrepareAttach=_=>RefreshTree();
                _tree.Start(BuildNodes(pack.Nodes));
                // _Ready can restyle or resize existing controls without changing the tree.
                SyncInputLayout();
#if SLIM2D_AUDIO
                if(live)_audio?.Start();
#endif
            }
            catch { Dispose();throw; }
        }
        private IReadOnlyDictionary<string,AnimationLibraryRecord>? _animationBank;
        private Node BuildNodes(NodeRecord[] records)
        {
            var nodes=new List<Node>();
            for(int i=0;i<records.Length;i++)
            {
                var r=records[i];
                if((i==0&&r.Parent!=-1)||(i>0&&(r.Parent<0||r.Parent>=i)))throw new InvalidDataException("bad parent index");
                Node n=r.Script!=null?Bindings.Create(r,_assets):r.Kind switch
                {
                    "Node"=>new Node(),"Timer"=>new Godot.Timer(),"Node2D"=>new Node2D(),"Camera2D"=>new Camera2D(),"TileMapLayer"=>new TileMapLayer(),"CanvasLayer"=>new CanvasLayer(),"Sprite2D"=>new Sprite2D(),"AnimatedSprite2D"=>new AnimatedSprite2D(),"AnimationPlayer"=>new AnimationPlayer(),"AnimationTree"=>new AnimationTree(),"Button"=>new Button(),"Control"=>new Control(),"HBoxContainer"=>new HBoxContainer(),"VBoxContainer"=>new VBoxContainer(),
                    "TextureRect"=>new TextureRect(),"ColorRect"=>new ColorRect(),"Panel"=>new Panel(),"PanelContainer"=>new PanelContainer(),
                    "MarginContainer"=>new MarginContainer(),"CenterContainer"=>new CenterContainer(),"GridContainer"=>new GridContainer(),"ScrollContainer"=>new ScrollContainer(),
                    "FileDialog"=>new FileDialog(),"OptionButton"=>new OptionButton(),"TabContainer"=>new TabContainer(),"HFlowContainer"=>new HFlowContainer(),"LineEdit"=>new LineEdit(),"SpinBox"=>new SpinBox(),"TextureButton"=>new TextureButton(),"CheckButton"=>new CheckButton(),"CheckBox"=>new CheckBox(),"HSlider"=>new HSlider(),"VSlider"=>new VSlider(),"ProgressBar"=>new ProgressBar(),"HSeparator"=>new HSeparator(),
#if SLIM2D_TEXT
                    "Label"=>new Label(),"RichTextLabel"=>new RichTextLabel(),
#endif
#if SLIM2D_AUDIO
                    "AudioStreamPlayer"=>new AudioStreamPlayer(),
#endif
                    _=>throw new InvalidDataException($"{r.Name}: unsupported node {r.Kind}")
                };
                n.Attach(r.Name,i==0?null:nodes[r.Parent]);
                if(r.ProcessMode is <0 or >4)throw new InvalidDataException("invalid node process mode");
                n.ProcessMode=(Node.ProcessModeEnum)r.ProcessMode;
                if(r.Owner>=i||r.Owner< -1)throw new InvalidDataException("invalid scene owner");
                if(r.Owner>=0)n.Owner=nodes[r.Owner];
                n.UniqueNameInOwner=r.Unique;
                if(n is CanvasItem item){item.ZIndex=r.Z;item.TextureFilter=(CanvasItem.TextureFilterEnum)r.TextureFilter;item.ShowBehindParent=r.BehindParent;item.ZAsRelative=r.ZRelative;item.TextureRepeat=(CanvasItem.TextureRepeatEnum)r.TextureRepeat;if(r.Material is {} m)item.Material=_assets.Material(m);}
                if(n is Node2D d)
                {
                    d.Position=new(r.X,r.Y);d.Visible=r.Node2DVisible;
                    if(r.Transform is {} t){d.Rotation=t.Rotation;d.Scale=new(t.ScaleX,t.ScaleY);d.Skew=t.Skew;}
                }
                if(n is FileDialog dialog&&r.FileDialog is {} spec)
                {
                    dialog.Title=spec.Title;dialog.FileMode=(FileDialog.FileModeEnum)spec.Mode;dialog.Access=(FileDialog.AccessEnum)spec.Access;
                    dialog.UseNativeDialog=spec.Native;dialog.Filters=spec.Filters;
                }
                if(n is Camera2D camera&&r.Camera is {} v)
                {
                    camera.Enabled=v.Enabled;camera.Zoom=new(v.ZoomX,v.ZoomY);
                    camera.Offset=new(v.OffsetX,v.OffsetY);camera.AnchorMode=(Camera2D.AnchorModeEnum)v.Anchor;
                    camera.IgnoreRotation=v.IgnoreRotation;
                }
                if(n is Godot.Timer timer&&r.Timer is {} time)
                {
                    if(time.Process is <0 or >1)throw new InvalidDataException("unsupported Timer callback");
                    timer.WaitTime=time.Wait;timer.OneShot=time.OneShot;timer.Autostart=time.Autostart;
                    timer.ProcessCallback=(Godot.Timer.TimerProcessCallback)time.Process;timer.IgnoreTimeScale=time.IgnoreTimeScale;
                }
                if(n is TileMapLayer map&&r.Tiles is {} tiles)
                {
                    map.Enabled=tiles.Enabled;map.Visible=tiles.Visible;
                    var mesh=_assets.TileMap(tiles);
                    map.Bind(new(tiles.Width,tiles.Height),mesh.Cells);
                    _tiles.Add(map,mesh);
                }
                if(n is AnimationPlayer player&&r.AnimationPlayer is {} tracks)_assets.BindAnimationPlayer(player,tracks,_animationBank);
                if(n is AnimationTree tree&&r.AnimationTree is {} graph)Assets.BindAnimationTree(tree,graph);
                if(n is AnimatedSprite2D animated&&r.Animation is {} animation)
                    _assets.BindAnimation(animated,animation);
                if(n is Sprite2D s)
                {
                    s.Texture=_assets.Load(r.Texture);s.Centered=r.Centered;s.Hframes=r.Hframes;s.Vframes=r.Vframes;s.Frame=r.Frame;s.Offset=new(r.SpriteOffsetX,r.SpriteOffsetY);
                }
                if(n is CanvasLayer l)l.Layer=r.Layer;
                if(n is Control c)
                {
                    if(r.Ui is { } u)
                    {
                        if(u.Anchors.Length!=4||u.Offsets.Length!=4)throw new InvalidDataException("invalid UI geometry");
                        c.Anchors=u.Anchors;c.Offsets=u.Offsets;c.Minimum=new(u.MinWidth,u.MinHeight);
                        c.Scale=new(u.ScaleX,u.ScaleY);c.Rotation=u.Rotation;c.PivotOffset=new(u.PivotX,u.PivotY);
                        c.HorizontalFlags=u.Horizontal;c.VerticalFlags=u.Vertical;c.Stretch=u.Stretch;
                        c.FocusMode=(Control.FocusModeEnum)u.FocusMode;
                        c.Visible=u.Visible;c.MouseFilter=(Control.MouseFilterEnum)u.Mouse;
                        if(u.ThemeType is {} variation)c.ThemeTypeVariation=variation;
                        if(u.Tooltip is {} tooltip)c.TooltipText=tooltip;
                        c.MouseDefaultCursorShape=(Control.CursorShape)u.Cursor;
                        c.ClipContents=u.Clip;c.MouseForcePassScrollEvents=u.PassScroll;
                        c.GrowHorizontal=(Control.GrowDirection)u.GrowX;c.GrowVertical=(Control.GrowDirection)u.GrowY;
                        if(u.Common is {} common)BindCommon(c,common);
                        if(c is BoxContainer box)
                        {
                            if(u.BoxAlignment is <0 or >2)throw new InvalidDataException("invalid box alignment");
                            box.Separation=u.Separation;box.Alignment=(BoxContainer.AlignmentMode)u.BoxAlignment;
                        }
                    }
                    else
                    {
                        c.Offsets=[r.X,r.Y,r.X+r.Width,r.Y+r.Height];
                        if(c is Button)c.FocusMode=Control.FocusModeEnum.All;
                    }
                }
#if SLIM2D_AUDIO
                if(n is AudioStreamPlayer a&&r.Audio is {} info)_audio!.Bind(a,info);
#endif
#if SLIM2D_TEXT
                if(n is Label label&&r.Label is {} layout)_text!.Bind(label,layout);
#endif
                nodes.Add(n);
            }
            for(int i=0;i<records.Length;i++)
                if(records[i].Ui?.Common?.Tab is {} tab&&nodes[i] is TabContainer tabs)
                {
                    if(tab.Titles.Length!=tabs.GetTabCount()||tab.Disabled.Length!=tab.Titles.Length||tab.Current>=tab.Titles.Length)
                        throw new InvalidDataException("invalid scene tabs");
                    for(int t=0;t<tab.Titles.Length;t++){tabs.SetTabTitle(t,tab.Titles[t]);tabs.SetTabDisabled(t,tab.Disabled[t]);}
                    if(tab.Current>=0)tabs.CurrentTab=tab.Current;
                }
            for(int i=0;i<records.Length;i++)
                if(records[i].Pressed is {} connections)
                    foreach(var connection in connections)
                    {
                        if(nodes[i] is not BaseButton button||(uint)connection.Target>=(uint)nodes.Count)
                            throw new InvalidDataException("invalid authored pressed connection");
                        SceneConnections.Connect(button,nodes[connection.Target],connection.Method);
                    }
            return nodes[0];
        }
        private void RefreshTree()
        {
            if(_sceneRevision==_tree!.Revision)return;
            _sceneRevision=_tree.Revision;
            var nodes=new List<Node>();
            static void Flatten(Node n,List<Node> into){into.Add(n);foreach(var c in n.Children)Flatten(c,into);}
            foreach(var child in _tree.Root.Children)Flatten(child,nodes);
            _nodes=nodes.ToArray();
            var paintNodes=new List<Node>(nodes.Count);
            static bool Behind(Node n)=>n is CanvasItem {ShowBehindParent:true,Parent:CanvasItem};
            static void FlattenPaint(Node n,List<Node> into)
            {
                foreach(var child in n.Children)if(Behind(child))FlattenPaint(child,into);
                into.Add(n);
                foreach(var child in n.Children)if(!Behind(child))FlattenPaint(child,into);
            }
            foreach(var child in _tree.Root.Children)FlattenPaint(child,paintNodes);
            _ordered=paintNodes.OrderBy(Layer).ThenBy(CanvasZ).ToArray();
            var previous=_focus?.Focused;
            _focus=new(_nodes.OfType<Control>().ToArray());_focus.Attach();_focus.Retain(previous);
            if(_armed!=null&&!_nodes.Contains(_armed))_armed=null;
            if(_keyArmed!=null&&!_nodes.Contains(_keyArmed))_keyArmed=null;
            if(_drag!=null&&!_nodes.Contains(_drag))_drag=null;
            if(_barDrag is {} bar&&!_nodes.Contains(bar.Owner))_barDrag=null;
            if(_standaloneDrag is {} standalone&&!_nodes.Contains(standalone.Bar))_standaloneDrag=null;
#if SLIM2D_TEXT
            if(_text is {} text)
                foreach(var label in _nodes.OfType<Label>())text.BindDynamic(label);
#endif
            Layout2D.Arrange(_tree.Root,_tree.ViewportSize);
            _layoutRevision=Control.LayoutRevision;
        }
        public void Run(string? capture,string? audioCapture,bool uiCheck,bool textCheck,bool sceneCheck)
        {
            if(audioCapture is not null)
            {
#if SLIM2D_AUDIO
                (_audio??throw new InvalidDataException("no audio in pack")).Capture(audioCapture);
#else
                throw new InvalidDataException("Audio capture requires the audio build");
#endif
            }
            if(capture is not null)
            {
                if(sceneCheck)
                {
                    for(int i=0;i<30&&!_tree!.QuitRequested;i++)
                    {
                        _frames.Drain();_loop.Tick(_tree.Root,_input,1.0/60);_frames.Drain();_tree.Flush();RefreshTree();
                    }
                    if(!_tree!.QuitRequested)throw new InvalidDataException("scene check did not finish");
                }
                else if(textCheck)
                {
#if SLIM2D_TEXT
                    var demo=_nodes[0].GetNode<Demo.TextProbe>("TextLayer/Example");
                    demo.Report("small");
                    Pointer(true,270,55);Pointer(false,270,55);
                    demo.Report("changed");
                    Resize(448,264);demo.Report("large");
#else
                    throw new InvalidDataException("text check requires text build");
#endif
                }
                else if(uiCheck)
                {
                    var probe=_nodes[0].GetNode<Demo.UiProbe>("Hud/Panel");
                    probe.Report("small");Resize(448,264);probe.Report("large");
                    probe.BeginFocus();
                    Key(5);Key(5);Key(7);Key(8);Key(6);Key(7);Key(8);
                }
                else
                {
                    Pointer(true,40,140);Pointer(false,190,145);
                    Pointer(true,40,140);Pointer(false,40,140);
                    Pointer(true,40,140);Pointer(false,40,140);
                }
                Capture(capture);
                return;
            }
            float* xy=stackalloc float[4];
            int* code=stackalloc int[4];
            long last=System.Diagnostics.Stopwatch.GetTimestamp();
            while(!_tree!.QuitRequested)
            {
#if SLIM2D_AUDIO
                _audio?.PumpSignals();
#endif
                int e;
                RefreshTextInput();
                while((e=Gpu.s2_poll_v7(_gpu,xy,code,out var utf8))!=0)
                {
                    if(e is 19 or 20)
                    {
                        if(ActiveTextEdit() is {} edit)
                        {
                            string text=utf8!=0?Gpu.String(utf8):"";
                            if(e==19)edit.CommitText(text);
                            else edit.SetPreedit(text,code[0],code[1]);
                        }
                        RefreshTextInput();
                        continue;
                    }
                    if(e==1)return;
                    if(e==17){_tree.Root.RequestClose();if(_tree.QuitRequested)break;continue;}
                    if(e==18){_tree.Root.NotifyFocus(true);_tree.NotifyWindowFocus(true);_tree.NotifyApplicationFocus(true);RefreshTextInput();continue;}
                    if(e is 2 or 3)
                        MouseButtonEvent((MouseButton)code[0],e==2,_surface.ToLogical(new(xy[0],xy[1])),code[2],doubleClick:code[1]==2);
                    else if(e==4)Resize((int)xy[0],(int)xy[1]);
                    else if(e==12)
                        MouseMotion(_surface.ToLogical(new(xy[0],xy[1])),new(xy[2],xy[3]),code[2]);
                    else if(e==13)
                    {
                        var point=_surface.ToLogical(new(xy[0],xy[1]));
                        if(xy[2]!=0)MouseWheel(xy[2]>0?MouseButton.WheelRight:MouseButton.WheelLeft,point,code[2],Math.Abs(xy[2]));
                        if(xy[3]!=0)MouseWheel(xy[3]>0?MouseButton.WheelUp:MouseButton.WheelDown,point,code[2],Math.Abs(xy[3]));
                    }
                    else if(e==15){TrackHover(_surface.ToLogical(new(xy[0],xy[1])));_tree.Root.NotifyMouse(true);}
                    else if(e==16){ClearHover();_tree.Root.NotifyMouse(false);}
                    else if(e==11){ResetDevices();_tree.Root.NotifyFocus(false);_tree.NotifyWindowFocus(false);_tree.NotifyApplicationFocus(false);}
                    else if(e is 9 or 10)DispatchKey(code[0],code[1],code[2],(uint)code[3],e==9);
                    RefreshTextInput();
                }
                if(_tree.QuitRequested)break;
                _frames.Drain();
                long now=System.Diagnostics.Stopwatch.GetTimestamp();
                var elapsed=(now-last)/(double)System.Diagnostics.Stopwatch.Frequency;
                _loop.Tick(_tree.Root,_input,elapsed);
                _frames.Drain();
                _tree.Flush();RefreshTree();
                if(_tree.Root.GuiIsDragging()&&!DragSourceIsAvailable())FinishGuiDrag();
                last=now;
                if(_layoutRevision!=Control.LayoutRevision)
                {
                    Layout2D.Arrange(_tree.Root,_tree.ViewportSize);
                    _layoutRevision=Control.LayoutRevision;
                }
                RefreshHover();
                TickTooltip(elapsed);
                UpdateCursorShape();
                Paint(null);
            }
        }
        public void Capture(string capture)
        {
            SyncInputLayout();
            var data=new byte[4*_width*_height];
            fixed(byte* b=data)Paint(b);
            using var file=File.Create(capture);
            file.Write(Encoding.ASCII.GetBytes($"P6\n{_width} {_height}\n255\n"));
            byte[] rgb=new byte[3*_width*_height];
            for(int i=0,j=0;i<data.Length;i+=4,j+=3)
            {rgb[j]=data[i];rgb[j+1]=data[i+1];rgb[j+2]=data[i+2];}
            file.Write(rgb);
        }
        public void Resize(int width,int height)
        {
            if(width is <1 or >4096||height is <1 or >4096||(_width==width&&_height==height))return;
            if(Gpu.s2_resize(_gpu,width,height)==0)throw Gpu.Fail("resize");
            _width=width;_height=height;
            RecalculateCanvas();
        }
        private void RecalculateCanvas()
        {
            var canvas=_canvas;
            int wantedX=_baseWidth,wantedY=_baseHeight;
            if(_tree?.Root is {} root)
            {
                canvas=root.ContentScaleMode==Window.ContentScaleModeEnum.Disabled?null:
                    new(root.ContentScaleAspect==Window.ContentScaleAspectEnum.Keep,root.ContentScaleAspect==Window.ContentScaleAspectEnum.Expand);
                if(root.ContentScaleSize is {X:>0,Y:>0} size){wantedX=size.X;wantedY=size.Y;}
            }
            _surface=CanvasSurface.Fit(canvas,wantedX,wantedY,_width,_height);
#if SLIM2D_TEXT
            if(_text is {} text)text.RasterScale=_surface.TextScale;
#endif
            if(_tree is {} tree&&tree.ViewportSize!=_surface.LogicalSize)
            {
                tree.ViewportSize=_surface.LogicalSize;
                Layout2D.Arrange(tree.Root,tree.ViewportSize);
            }
            RefreshHover(force:true);
        }
        private void Key(int kind)
        {
            if(kind is 5 or 6)_focus.Tab(kind==6);
            else if(kind==7)
            {
                _keyArmed=_focus.Focused as BaseButton;
                if(_keyArmed?.IsVisibleInTree()==true&&_keyArmed.CanProcess())_keyArmed.EmitDown();
            }
            else if(kind==8)
            {
                var b=_keyArmed;_keyArmed=null;
                if(b is not null)b.EmitUp(b==_focus.Focused&&b.IsVisibleInTree()&&b.CanProcess());
            }
        }
        private static int CanvasZ(Node n)=>n is CanvasItem c?c.ZIndex+(c.ZAsRelative&&n.Parent is CanvasItem p?CanvasZ(p):0):0;
        private static int Layer(Node n)=>n is AcceptDialog dialog?dialog.OverlayLayer:n is PopupPanel?9_000:n is CanvasLayer l?l.Layer:n.Parent is {} p?Layer(p):0;
        private void Paint(byte* capture)
        {
#if SLIM2D_TEXT
            _text?.Prepare();
#endif
            if(Gpu.s2_begin(_gpu)==0)throw Gpu.Fail("begin");
            UiRect? activeClip=null;
            SetClip(null,ref activeClip);
            float* rect=stackalloc float[4];
            float* paint=stackalloc float[PaintLength];
            float* affine=stackalloc float[6];
            var surface=_surface.Transform;
            foreach(var n in _ordered)
            {
                if(n is CanvasItem notification)notification.FlushCanvasTransformNotification();
                if(!n.IsDialogBranchVisible())continue;
                Texture2D? drawTexture=null;
                Rect2? sourceRegion=null;
                var transform=surface;
                if(n is Control control)
                {
                    var clipping=control.AncestorClip();
                    if(control is ItemList or RichTextLabel or TextEdit or Tree or Label {ClipText:true})clipping=clipping?.Intersect(control.CanvasBounds(control.Size))??control.CanvasBounds(control.Size);
                    if(control.IsVisibleInTree()&&SetClip(clipping,ref activeClip))
                    {
                        var controlTransform=surface*control.GetGlobalTransformWithCanvas();
                        PaintControl(control,controlTransform,rect,paint,affine);
                        PaintDrawList(control,controlTransform,rect,paint,affine);
                    }
                    continue;
                }
                if(n is not CanvasItem item||!item.IsVisibleInTree()||!SetClip(item.AncestorClip(),ref activeClip))continue;
                if(n is Node2D canvas)
                {
                    PaintDrawList(canvas,surface*canvas.GetGlobalTransformWithCanvas(),rect,paint,affine);
                }
                if(n is TileMapLayer {Enabled:true,Visible:true} map&&_tiles.TryGetValue(map,out var mesh))
                {
                    if(mesh.Buffer!=0)
                    {
                        SetTint(paint,map.ResolveModulation());
                        PaintTiles(mesh,surface*map.GetGlobalTransformWithCanvas(),CanvasPipeline(map,paint,true),paint);
                    }
                    continue;
                }
                if(n is Sprite2D {Visible:true,Texture:{} a} s)
                {
                    transform=surface*s.GetGlobalTransformWithCanvas();
                    sourceRegion=s.GetFrameRegion();
                    var size=sourceRegion?.Size??a.GetSize();
                    rect[0]=s.Offset.X-(s.Centered?size.X/2:0);rect[1]=s.Offset.Y-(s.Centered?size.Y/2:0);
                    rect[2]=size.X;rect[3]=size.Y;drawTexture=a;
                }
                else if(n is AnimatedSprite2D {Visible:true,CurrentTexture:{} frame} animated)
                {
                    transform=surface*animated.GetGlobalTransformWithCanvas();
                    rect[0]=animated.Offset.X-(animated.Centered?frame.GetWidth()/2f:0);
                    rect[1]=animated.Offset.Y-(animated.Centered?frame.GetHeight()/2f:0);
                    rect[2]=frame.GetWidth();rect[3]=frame.GetHeight();drawTexture=frame;
                    if(animated.FlipH||animated.FlipV)
                    {
                        transform*=new Transform2D(new(animated.FlipH?-1:1,0),new(0,animated.FlipV?-1:1),
                            new(animated.FlipH?2*rect[0]+rect[2]:0,animated.FlipV?2*rect[1]+rect[3]:0));
                    }
                }
                else continue;
                affine[0]=transform.X.X;affine[1]=transform.X.Y;affine[2]=transform.Y.X;affine[3]=transform.Y.Y;
                affine[4]=transform.Origin.X;affine[5]=transform.Origin.Y;
                if(drawTexture is {} viewTexture)
                {
                    var pipeline=CanvasPipeline(item,paint);
                    SetTint(paint,item.ResolveModulation());
                    SubmitTexture(pipeline,item,viewTexture,sourceRegion,sourceRegion is not null,rect,paint,affine);
                }
            }
            if(Gpu.s2_end(_gpu,capture)==0)throw Gpu.Fail("end");
            _tree?.EmitPostDraw();
        }
        public void Dispose()
        {
            _tree?.Dispose();
#if SLIM2D_AUDIO
            _audio?.Dispose();
#endif
#if SLIM2D_TEXT
            _text?.Dispose();
#endif
            ClearSolidBatches();
            _assets.Dispose();
            if(_white!=0)Gpu.s2_free_texture(_gpu,_white);
            Gpu.s2_close(_gpu);
        }
    }
}
