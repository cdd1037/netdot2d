using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost : IDisposable
{
    private readonly nint _rootGpu;
    private readonly PackGpuBackend _packBackend;
    private nint _gpu;
    private readonly Assets _assets;
    private readonly nint _white;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TileMapLayer,TileLayerState> _tiles=new();
    private Node[] _nodes=[];
    private Dictionary<Viewport,CanvasItem[]> _paintOrder=[];
    private bool _refreshingTree;
    private BaseButton? _armed,_keyArmed;
    private readonly UiFocus _mainFocus=new([]);
    private readonly ActionState _input;
    private readonly FrameLoop _loop;
    private int _width,_height;
    private readonly int _baseWidth,_baseHeight;
    private readonly CanvasRecord? _canvas;
    private CanvasSurface _surface,_rootSurface;
    private WindowPixels _windowPixels=new(Vector2.One),_rootPixels=new(Vector2.One);
    private uint _rootWindowId;
    private Vector2 WindowToCanvas(Vector2 point)=>_surface.ToLogical(_windowPixels.ToPixels(point));
    private SceneTree? _tree;
    private long _sceneRevision=-1;
    public int ExitCode=>_tree?.ExitCode??0;
#if NETDOT2D_TEXT
    private TextHost? _text;
#endif
#if NETDOT2D_AUDIO
    private AudioHost? _audio;
#endif
    private readonly FrameContext _frames;
    public PlayerHost(ScenePack pack,PackFiles files,bool live,FrameContext frames,PackedNodeProfile nodes,Func<ScriptBinding,Node>? bindScript)
    {
        _frames=frames;
        var title=pack.ApplicationName??"";
        ProjectSettings.ConfigureApplication(title,pack.ApplicationVersion);
        var marker=Path.Combine(AppContext.BaseDirectory,"netdot2d.devroot");
        string? source=null;
        if(File.Exists(marker))
        {
            var candidate=File.ReadAllText(marker).TrimEnd('\r','\n');
            if(Path.IsPathFullyQualified(candidate)&&File.Exists(Path.Combine(candidate,"project.godot")))
                source=candidate;
        }
        ProjectSettings.ConfigurePaths(files.Directory,pack.UserData,source);
        if(files.IsArchive)ProjectSettings.ConfigurePackedResources(files.Open,files.Exists,files.FindSlice);
        if(pack.Shaders?.Any(entry=>!PackResourcePath.IsShader(entry.Key)||entry.Value is not {Length:64}||!entry.Value.All(char.IsAsciiHexDigitLower))==true)
            throw new InvalidDataException("invalid named shader index");
        if(pack.Textures?.Any(entry=>!PackResourcePath.IsTexture(entry.Key))==true)
            throw new InvalidDataException("invalid res:// texture index");
        if(pack.ClearColor is {} color&&(color.Length!=4||Array.Exists(color,c=>!float.IsFinite(c))))
            throw new InvalidDataException("invalid project clear color");
        _baseWidth=_width=pack.Width;_baseHeight=_height=pack.Height;_canvas=pack.Canvas;
        _rootSurface=_surface=CanvasSurface.Fit(_canvas?.Aspect,_baseWidth,_baseHeight,_width,_height);
        _input=new((pack.Actions??[]).Select(a=>new InputAction(a.Name,a.Deadzone,
            a.Bindings.Select(b=>new ActionBinding(b.Kind,b.Code,b.Modifiers)).ToArray())));
        _loop=new(pack.PhysicsHz);Input.UseState(_input);
        if(pack.BootColor is {} boot&&(boot.Length!=4||Array.Exists(boot,c=>!float.IsFinite(c))))
            throw new InvalidDataException("invalid boot splash color");
        var packBackend=_packBackend=PackGpu.Detect(files.Exists);
        _gpu=_rootGpu=OpenRoot(pack,live,packBackend,title);
        if(_gpu==0)throw Gpu.Fail("open");
        _assets=new(_gpu,files,packBackend);
        _assets.BeforeTextureChange=texture=>
        {
            if(_quadCount>0&&_quadState.Texture==texture)FlushCanvasQuads();
        };
        try
        {
            if(pack.ClearColor is [var r,var g,var b,_])Gpu.s2_clear_rgb(_gpu,r,g,b);
            Gpu.s2_window_extent(_gpu,out int pixelsX,out int pixelsY,out int pointsX,out int pointsY);
            ResizeOutput(pixelsX,pixelsY,pointsX,pointsY);
            Console.WriteLine($"GPU {Gpu.String(Gpu.s2_driver(_gpu))}");
            var records=pack.Nodes.Concat((pack.Scenes??new()).Values.SelectMany(n=>n)).ToArray();
            _white=_assets.CreateTexture(1,1,[255,255,255,255]);
#if NETDOT2D_AUDIO
            AudioServer.Configure((pack.AudioBuses??[]).Select(b=>(b.Name,b.VolumeDb,b.Muted)));
            if(records.Any(n=>n.Audio is not null))_audio=new AudioHost(files);
#else
            if(records.Any(n=>n.Audio is not null))throw new InvalidDataException("Audio pack requires the audio build");
#endif
#if NETDOT2D_TEXT
            // Scripts can construct text controls even when no packed node uses text.
            _text=new TextHost(_assets,files){RasterScale=_surface.TextScale};
            _text.EnableSystemFontResolution();
#else
            if(UsesText(pack,records))
                throw new InvalidDataException("Label pack requires the text build");
#endif
            var scenes=new SceneBinder(pack,_assets,(map,atlas)=>_tiles.Add(map,new(atlas,_assets)),nodes,bindScript
#if NETDOT2D_AUDIO
                ,_audio
#endif
#if NETDOT2D_TEXT
                ,_text
#endif
                );
            _tree=scenes.CreateTree(_surface.LogicalSize);
            _tree.Root.Title=title;
            _tree.Root.Unresizable=!pack.WindowResizable;
            _tree.Root.GuiEmbedSubwindows=pack.EmbedSubwindows;
            _tree.Root.FullscreenShortcutEnabled=pack.FullscreenShortcutEnabled;
            _tree.NativeWindowEntered=window=>RegisterChild(window,live);
            _tree.NativeWindowExited=UnregisterChild;
            _tree.Root.ContentScaleSize=new(_baseWidth,_baseHeight);
            if(_canvas is {} startCanvas)
            {
                _tree.Root.ContentScaleMode=Window.ContentScaleModeEnum.CanvasItems;
                _tree.Root.ContentScaleAspect=(Window.ContentScaleAspectEnum)startCanvas.Aspect;
            }
            _tree.Root.ContentScaleChanged+=RecalculateCanvas;
#if NETDOT2D_TEXT
            _tree.GetEngineDefaultFont=_text!.GetEngineDefaultFont;
            if(pack.ProjectFont is {} font)
            {
                var (theme,resource)=_text!.BindProjectFont(font);
                _tree.BindProjectFont(theme,resource);
            }
#endif
#if NETDOT2D_AUDIO
            _tree.AudioHostFactory=()=>
            {
                if(_audio is null)
                    _tree.InitializedAudioHost=_audio=new AudioHost(files);
                if(live)_audio.Start();
                return _audio;
            };
            _tree.AudioDriverName=()=>live?((AudioHost)_tree.AudioHostFactory()).DriverName:"Dummy";
#endif
            if(live)
            {
                var backend=new SdlWindow(_gpu,_assets,NativeWindowFrame);
                _tree.Root.Backend=backend;
                _x11Focus=backend.Driver=="x11";
                _rootWindowId=(uint)_tree.Root.GetWindowId();
                _tree.ShowNativeFileDialog=new NativeFileDialog(_gpu,_frames).Show;
            }
            if(pack.ProjectTheme is {} presentTheme)_tree.ProjectTheme=scenes.BindTheme(presentTheme);
            _tooltipDelay=double.IsFinite(pack.TooltipDelay)?Math.Clamp(pack.TooltipDelay,0,10):.5;
            _tree.NodeRemoved+=ReleaseSolidBatch;
            _tree.NodeRemoved+=ReleaseTileOverrides;
            _tree.NodeRemoved+=RetireDetachedViewport;
            _tree.ViewportInputPushed=PushViewportInput;
            _tree.GlobalInputPushed=PushGlobalInput;
            _tree.ViewportReadback=ReadViewportImage;
            _tree.Root.ForceDragRequested=BeginForcedDrag;
            _tree.Root.HoveredControl=()=>HoveredIn(_tree.Root);
            _tree.Root.FocusOwner=()=>_mainFocus.Focused is { } c&&c.IsInsideTree()&&c.IsVisibleInTree()?c:null;
            _mainFocus.PrepareNavigation=SyncInputLayout;
            _tree.PrepareControl=BindControl;
            _tree.Start(scenes.CreateEntry());
            if(live)
            {
                // Use the actual client size for the first paint, even before a resize event is delivered.
                Gpu.s2_window_extent(_rootGpu,out int initialPixelsX,out int initialPixelsY,out int initialPointsX,out int initialPointsY);
                ResizeOutput(initialPixelsX,initialPixelsY,initialPointsX,initialPointsY);
            }
            // _Ready can restyle or resize existing controls without changing the tree.
            SyncInputLayout();
#if NETDOT2D_AUDIO
            if(live)_audio?.Start();
#endif
        }
        catch(Exception error) { ResourceCleanup.Dispose(this,error);throw; }
    }
    private static bool UsesText(ScenePack pack,NodeRecord[] records)=>
        pack.ProjectFont is not null||pack.ProjectTheme is not null||records.Any(r=>
            r.Label is not null||r.Window?.TitleFont is not null||r.Window?.Theme is not null||r.Ui?.Common is { } common&&
            // Empty button captions are a fallback for text-enabled builds,
            // not a requirement for a pack with icon-only buttons in Core.
            (common.Caption is {} caption&&(caption.Text.Length!=0||r.Kind is not ("Button" or "CheckBox"))||
                common.Theme is not null||common.Overrides?.Any(o=>o.Kind=="font")==true));

    private void BindControl(Control control)
    {
        var view=control.GetViewport();
        var focus=view switch
        {
            SubViewport offscreen=>offscreen.InputFocus,
            Window window when _childWindows.TryGetValue(window,out var child)=>child.Focus,
            _=>_mainFocus,
        };
        focus.PrepareNavigation??=_mainFocus.PrepareNavigation;
        control.UiFocus=focus;
#if NETDOT2D_TEXT
        if(control is Label label)_text?.BindDynamic(label);
#endif
    }

    private void RefreshTree()
    {
        if(_refreshingTree||_sceneRevision==_tree!.Revision)return;
        _refreshingTree=true;
        try { RebuildTreeCaches(); }
        finally { _refreshingTree=false; }
    }

    private void RebuildTreeCaches()
    {
        _sceneRevision=_tree!.Revision;
        var nodes=new List<Node>();
        static void Flatten(Node n,List<Node> into){into.Add(n);foreach(var c in n.Children)Flatten(c,into);}
        foreach(var child in _tree.Root.Children)Flatten(child,nodes);
        _nodes=nodes.ToArray();
        _viewportNodes=_nodes.OfType<SubViewport>().ToArray();
        _viewportTextureConsumers=_nodes.OfType<CanvasItem>()
            .Where(item=>item is SubViewportContainer or TextureRect or Sprite2D).ToArray();
        var paintNodes=new List<CanvasItem>();
        static bool Behind(Node n)=>n is CanvasItem {ShowBehindParent:true,Parent:CanvasItem};
        static void FlattenPaint(Node n,List<CanvasItem> into)
        {
            foreach(var child in n.Children)if(Behind(child))FlattenPaint(child,into);
            if(n is CanvasItem item)into.Add(item);
            foreach(var child in n.Children)if(!Behind(child))FlattenPaint(child,into);
        }
        foreach(var child in _tree.Root.Children)FlattenPaint(child,paintNodes);
        _paintOrder=paintNodes.Where(item=>item.ProspectiveViewport() is not null)
            .GroupBy(item=>item.ProspectiveViewport()!)
            .ToDictionary(group=>group.Key,group=>group.OrderBy(Layer).ThenBy(CanvasZ).ToArray());
        var focusGroups=_nodes.OfType<Control>().ToLookup(c=>c.ProspectiveViewport());
        _mainFocus.Rebind(focusGroups[_tree.Root].ToArray());
        foreach(var child in _childWindows.Values.ToArray())child.Focus.Rebind(focusGroups[child.Node].ToArray());
        if(_viewportNodes.Length>0)
        {
            foreach(var viewport in _viewportNodes)
            {
                viewport.InputFocus.Rebind(focusGroups[viewport].ToArray());
                viewport.HoveredControl=()=>HoveredIn(viewport);
            }
        }
        if(_armed!=null&&!_nodes.Contains(_armed))_armed=null;
        if(_keyArmed!=null&&!_nodes.Contains(_keyArmed))_keyArmed=null;
        if(_drag!=null&&!_nodes.Contains(_drag))_drag=null;
        if(_scrollPress is {} press&&!_nodes.Contains(press.Owner is {} owner?owner:press.Bar))_scrollPress=null;
        _layoutRevision=Control.LayoutRevision;
        ArrangeAllSurfaces();
    }
    private double _tileTime;
    private void TickScene(double elapsed)
    {
        _tileTime+=elapsed*Engine.TimeScale;
        _loop.Tick(_tree!.Root,_input,elapsed);
        _frames.Drain();
        _tree.Flush();
        RefreshTree();
    }
    private static nint OpenRoot(ScenePack pack,bool live,PackGpuBackend backend,string title)
    {
        // Window overrides change the client area, not the project's base canvas size.
        int width=live&&pack.WindowWidth>0?pack.WindowWidth:pack.Width;
        int height=live&&pack.WindowHeight>0?pack.WindowHeight:pack.Height;
        static uint Byte(float v)=>(uint)MathF.Round(Math.Clamp(v,0,1)*255);
        uint rgb=pack.BootColor is [var r,var g,var b,_]?(Byte(r)<<16)|(Byte(g)<<8)|Byte(b):0x242424;
        try { return Gpu.s2_open_root(width,height,live?1:0,rgb,(int)backend,title,pack.WindowResizable?1:0); }
        catch(EntryPointNotFoundException e)
        {
            throw new InvalidDataException("This game requires a matching NetDot2D native bridge.",e);
        }
    }

    public void Resize(int width,int height)=>ResizeOutput(width,height,width,height);
    private void ResizeOutput(int width,int height,int pointsX,int pointsY)
    {
        if(width<1||height<1||pointsX<1||pointsY<1)return;
        var scale=WindowPixels.Measure(width,height,pointsX,pointsY);
        bool resized=_width!=width||_height!=height;
        if(!resized&&_rootPixels==scale)return;
        if(resized&&Gpu.s2_resize(_rootGpu,width,height)==0)throw Gpu.Fail($"resize root to {width}×{height}");
        if(resized)_rootReadbackReady=false;
        _width=width;_height=height;
        _rootPixels=scale;
        _lastTextArea=null;
        RecalculateCanvas();
    }
    private void RecalculateCanvas()
    {
        var tree=_tree;
        var previous=_rootSurface;
        var previousScale=tree?.Root.StretchTransform.Scale;
        _rootSurface=tree is null
            ?CanvasSurface.Fit(_canvas?.Aspect,_baseWidth,_baseHeight,_width,_height)
            :CanvasSurface.ForWindow(tree.Root,_width,_height,_width,_height);
        if(_gpu==_rootGpu&&!_drawingSurface)UseSurface(_rootGpu,_rootSurface,_rootPixels,null,null);
        if(tree is not null)
        {
            var stretch=_rootSurface.WindowTransform(_rootPixels);
            tree.Root.StretchTransform=stretch;
            if(tree.ViewportSize!=_rootSurface.LogicalSize)
            {
                Control.InvalidateLayout(tree.Root);
                tree.ViewportSize=_rootSurface.LogicalSize;
                ArrangeRootSurface();
            }
            else if(previous.Width!=_rootSurface.Width||previous.Height!=_rootSurface.Height||previousScale!=stretch.Scale)
            {
                // Handlers must see the updated stretch even when the logical canvas did not resize.
                Control.InvalidateLayout(tree.Root);
                tree.Root.EmitSizeChanged();
            }
        }
        if(_gpu==_rootGpu&&!_drawingSurface)RefreshHover(force:true);
    }
    private static int CanvasZ(Node n)=>n is CanvasItem c?c.ZIndex+(c.ZAsRelative&&n.Parent is CanvasItem p?CanvasZ(p):0):0;
    private static int Layer(Node n)=>n is AcceptDialog dialog?dialog.OverlayLayer:n is PopupPanel?9_000:n is Window {ManagedEmbedded:true} w?w.EmbeddedLayer:n is CanvasLayer l?l.Layer:n.Parent is {} p?Layer(p):0;
    public void Dispose()
    {
        _tree?.Dispose();
#if NETDOT2D_AUDIO
        _audio?.Dispose();
#endif
#if NETDOT2D_TEXT
        _text?.Dispose();
#endif
        ClearSolidBatches();
        _assets.Dispose();
        if(_white!=0)Gpu.s2_free_texture(_gpu,_white);
        DisposeOffscreenViewports();
        DisposeChildren();
        Gpu.s2_close(_rootGpu);
    }
}
