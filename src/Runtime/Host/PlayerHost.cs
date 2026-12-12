using Godot;
using NetDot2D.Pack;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost : IDisposable
{
    private readonly nint _rootGpu;
    private nint _gpu;
    private readonly Assets _assets;
    private readonly nint _white;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TileMapLayer,TileLayerState> _tiles=new();
    private Node[] _nodes=[];
    private Node[] _ordered=[];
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
        ProjectSettings.ConfigurePaths(files.Directory,pack.UserData);
        if(files.IsArchive)ProjectSettings.ConfigurePackedResources(files.Open,files.Exists,files.FindSlice);
        if(pack.Shaders?.Any(entry=>!PackResourcePath.IsShader(entry.Key)||entry.Value is not {Length:64}||!entry.Value.All(char.IsAsciiHexDigitLower))==true)
            throw new InvalidDataException("invalid named shader index");
        if(pack.Textures?.Any(entry=>!PackResourcePath.IsTexture(entry.Key))==true)
            throw new InvalidDataException("invalid res:// texture index");
        if(pack.ClearColor is {} color&&(color.Length!=4||Array.Exists(color,c=>!float.IsFinite(c))))
            throw new InvalidDataException("invalid project clear color");
        _baseWidth=_width=pack.Width;_baseHeight=_height=pack.Height;_canvas=pack.Canvas;
        _rootSurface=_surface=CanvasSurface.Fit(_canvas,_baseWidth,_baseHeight,_width,_height);
        _input=new((pack.Actions??[]).Select(a=>new InputAction(a.Name,a.Deadzone,
            a.Bindings.Select(b=>new ActionBinding(b.Kind,b.Code,b.Modifiers)).ToArray())));
        _loop=new(pack.PhysicsHz);Input.UseState(_input);
        if(pack.BootColor is {} boot&&(boot.Length!=4||Array.Exists(boot,c=>!float.IsFinite(c))))
            throw new InvalidDataException("invalid boot splash color");
        _gpu=_rootGpu=OpenRoot(pack,live);
        if(_gpu==0)throw Gpu.Fail("open");
        _assets=new(_gpu,files);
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
            _white=_assets.CreateTexture(1,1,[255,255,255,255]);_assets.Program("default");
#if NETDOT2D_AUDIO
            AudioServer.Configure((pack.AudioBuses??[]).Select(b=>(b.Name,b.VolumeDb,b.Muted)));
            if(records.Any(n=>n.Audio is not null))_audio=new AudioHost(files);
#else
            if(records.Any(n=>n.Audio is not null))throw new InvalidDataException("Audio pack requires the audio build");
#endif
#if NETDOT2D_TEXT
            if(UsesText(pack,records,includeEmptyButtonCaptions:true))
            {
                _text=new TextHost(_assets,files){RasterScale=_surface.TextScale};
                _text.EnableSystemFontResolution();
            }
#else
            if(UsesText(pack,records,includeEmptyButtonCaptions:false))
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
            _tree.Root.GuiEmbedSubwindows=pack.EmbedSubwindows;
            _tree.Root.FullscreenShortcutEnabled=pack.FullscreenShortcutEnabled;
            _tree.NativeWindowEntered=window=>RegisterChild(window,live);
            _tree.NativeWindowExited=UnregisterChild;
            _tree.Root.ContentScaleSize=new(_baseWidth,_baseHeight);
            if(_canvas is {} startCanvas)
            {
                _tree.Root.ContentScaleMode=Window.ContentScaleModeEnum.CanvasItems;
                _tree.Root.ContentScaleAspect=startCanvas.Expand?Window.ContentScaleAspectEnum.Expand:
                    startCanvas.KeepAspect?Window.ContentScaleAspectEnum.Keep:Window.ContentScaleAspectEnum.Ignore;
            }
            _tree.Root.ContentScaleChanged+=RecalculateCanvas;
#if NETDOT2D_TEXT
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
                var backend=new SdlWindow(_gpu,_assets);
                _tree.Root.Backend=backend;
                _x11Focus=backend.Driver=="x11";
                _rootWindowId=(uint)_tree.Root.GetWindowId();
                _tree.ShowNativeFileDialog=new NativeFileDialog(_gpu,_frames).Show;
            }
            Godot.ProjectSettings.ConfigureApplicationVersion(pack.ApplicationVersion);
            if(pack.ProjectTheme is {} presentTheme)_tree.ProjectTheme=scenes.BindTheme(presentTheme);
            _tooltipDelay=double.IsFinite(pack.TooltipDelay)?Math.Clamp(pack.TooltipDelay,0,10):.5;
            _tree.NodeRemoved+=ReleaseSolidBatch;
            _tree.NodeRemoved+=ReleaseTileOverrides;
            _tree.WindowInputPushed=PushWindowInput;
            _tree.Root.ForceDragRequested=BeginForcedDrag;
            _tree.Root.HoveredControl=()=>HoveredIn(_tree.Root);
            _tree.Root.FocusOwner=()=>_mainFocus.Focused is { } c&&c.IsInsideTree()&&c.IsVisibleInTree()?c:null;
            _tree.PrepareAttach=_=>RefreshTree();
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
    private static bool UsesText(ScenePack pack,NodeRecord[] records,bool includeEmptyButtonCaptions)=>
        pack.ProjectFont is not null||pack.ProjectTheme is not null||records.Any(r=>
            r.Label is not null||r.Window?.TitleFont is not null||r.Window?.Theme is not null||r.Ui?.Common is { } common&&
            // Empty button captions are a fallback for text-enabled builds,
            // not a requirement for a pack with icon-only buttons in Core.
            (common.Caption is {} caption&&(includeEmptyButtonCaptions||caption.Text.Length!=0||r.Kind is not ("Button" or "CheckBox"))||
                common.Theme is not null||common.Overrides?.Any(o=>o.Kind=="font")==true));

    private void RefreshTree()
    {
        if(_sceneRevision==_tree!.Revision)return;
        _sceneRevision=_tree.Revision;
        var nodes=new List<Node>();
        static void Flatten(Node n,List<Node> into){into.Add(n);foreach(var c in n.Children)Flatten(c,into);}
        foreach(var child in _tree.Root.Children)Flatten(child,nodes);
        _nodes=nodes.ToArray();
        _viewportNodes=_nodes.OfType<SubViewport>().ToArray();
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
        if(_barDrag is {} bar&&!_nodes.Contains(bar.Owner))_barDrag=null;
        if(_standaloneDrag is {} standalone&&!_nodes.Contains(standalone.Bar))_standaloneDrag=null;
#if NETDOT2D_TEXT
        if(_text is {} text)
            foreach(var label in _nodes.OfType<Label>())text.BindDynamic(label);
#endif
        Layout2D.Arrange(_tree.Root,_tree.ViewportSize);
        _layoutRevision=Control.LayoutRevision;
    }
    private long _lastFrameTick;
    private bool _explicitEventPump=true,_liveFrameActive,_nativeQuit;
    private ExceptionDispatchInfo? _liveFrameError;

    public void Run()
    {
        var context=GCHandle.Alloc(this);
        try
        {
            _lastFrameTick=System.Diagnostics.Stopwatch.GetTimestamp();
            while(!_tree!.QuitRequested&&!_nativeQuit)
            {
                if(_explicitEventPump)
                {
                    try
                    {
                        if(Gpu.s2_pump_live(&OnLiveResize,GCHandle.ToIntPtr(context))==0)
                            throw Gpu.Fail("pump live events");
                    }
                    catch(EntryPointNotFoundException) { _explicitEventPump=false; }
                    _liveFrameError?.Throw();
                }
                RunFrame();
            }
        }
        finally { context.Free(); }
    }

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static void OnLiveResize(nint context)
    {
        var host=(PlayerHost)GCHandle.FromIntPtr(context).Target!;
        // A frame can itself make SDL window calls. Never run a frame recursively,
        // and never let a managed exception escape through the native event pump.
        if(host._liveFrameActive||host._liveFrameError is not null)return;
        host._liveFrameActive=true;
        try { host.RunFrame(); }
        catch(Exception error) { host._liveFrameError=ExceptionDispatchInfo.Capture(error); }
        finally { host._liveFrameActive=false; }
    }

    private void RunFrame()
    {
        if(_tree!.QuitRequested||_nativeQuit)return;
        float* xy=stackalloc float[4];
        int* code=stackalloc int[4];
#if NETDOT2D_AUDIO
        _audio?.PumpSignals();
#endif
        InChild(_keyboardChild,RefreshTextInput);
        while(true)
        {
            // In SDL's modal drag callback only drain already queued events.
            // Calling SDL_PollEvent there would try to pump OS messages again.
            var e=(WindowEvent)(_explicitEventPump
                ?Gpu.s2_poll_queued(_rootGpu,xy,code,out var utf8,out var windowId)
                :Gpu.s2_poll_v9(_rootGpu,xy,code,out utf8,out windowId));
            if(e==WindowEvent.None)break;
            if(e==WindowEvent.Quit){_nativeQuit=true;return;}
            ChildWindow? child=null;
            if(windowId!=0&&windowId!=_rootWindowId&&!_childIds.TryGetValue(windowId,out child))continue;
            if(child is null)DispatchWindowEvent(e,null,xy,code,utf8);
            else InChild(child,()=>DispatchWindowEvent(e,child,xy,code,utf8));
            DrainReleasedWindows();
            if(_tree.QuitRequested)return;
        }
        FlushApplicationFocus();
        _frames.Drain();
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        double elapsed=(now-_lastFrameTick)/(double)System.Diagnostics.Stopwatch.Frequency;
        _lastFrameTick=now;
        TickScene(elapsed);
        if(_tree.Root.GuiIsDragging()&&!DragSourceIsAvailable())FinishGuiDrag();
        SyncInputLayout();
        InChild(_pointerChild,()=>
        {
            RefreshHover();
            if(_activeChild is null&&_hoverSubviewContainer is null)TickTooltip(elapsed);
            else ResetTooltip();
            UpdateCursorShape();
        });
        DrainReleasedWindows();
        PaintOffscreenViewports();
        Paint(null);
        PaintChildren();
        FinishRenderFrame();
    }
    private void FinishRenderFrame()
    {
        _assets.CollectUnusedTextures();
        _tree?.EmitPostDraw();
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
    private static nint OpenRoot(ScenePack pack,bool live)
    {
        if(!live)return Gpu.s2_open(pack.Width,pack.Height,0);
        static uint Byte(float v)=>(uint)MathF.Round(Math.Clamp(v,0,1)*255);
        uint rgb=pack.BootColor is [var r,var g,var b,_]?(Byte(r)<<16)|(Byte(g)<<8)|Byte(b):0x242424;
        try { return Gpu.s2_open_with_boot_color(pack.Width,pack.Height,rgb); }
        catch(EntryPointNotFoundException) { return Gpu.s2_open(pack.Width,pack.Height,1); }
    }

    public void Resize(int width,int height)=>ResizeOutput(width,height,width,height);
    private void ResizeOutput(int width,int height,int pointsX,int pointsY)
    {
        if(width is <1 or >4096||height is <1 or >4096||pointsX<1||pointsY<1)return;
        var scale=WindowPixels.Measure(width,height,pointsX,pointsY);
        bool resized=_width!=width||_height!=height;
        if(!resized&&_windowPixels==scale)return;
        if(resized&&Gpu.s2_resize(_gpu,width,height)==0)throw Gpu.Fail("resize");
        _width=width;_height=height;
        _rootPixels=_windowPixels=scale;
        _lastTextArea=null;
        RecalculateCanvas();
    }
    private void RecalculateCanvas()
    {
        var previous=_rootSurface;
        var previousScale=_tree?.Root.StretchTransform.Scale;
        var canvas=_canvas;
        int wantedX=_baseWidth,wantedY=_baseHeight;
        if(_tree?.Root is {} root)
        {
            canvas=root.ContentScaleMode==Window.ContentScaleModeEnum.Disabled?null:
                new(root.ContentScaleAspect==Window.ContentScaleAspectEnum.Keep,root.ContentScaleAspect==Window.ContentScaleAspectEnum.Expand);
            if(root.ContentScaleSize is {X:>0,Y:>0} size){wantedX=size.X;wantedY=size.Y;}
        }
        _surface=CanvasSurface.Fit(canvas,wantedX,wantedY,_width,_height);
        if(_tree?.Root is {} window)
        {
            _surface=_surface with {LogicalSize=_surface.LogicalSize/window.ContentScaleFactor};
            SetStretch(window,_surface,_windowPixels);
        }
        _rootSurface=_surface;
#if NETDOT2D_TEXT
        if(_text is {} text)text.RasterScale=_surface.TextScale;
#endif
        if(_tree is {} tree)
        {
            if(tree.ViewportSize!=_surface.LogicalSize)
            {
                tree.ViewportSize=_surface.LogicalSize;
                Layout2D.Arrange(tree.Root,tree.ViewportSize);
            }
            else if(previous.Width!=_rootSurface.Width||previous.Height!=_rootSurface.Height||
                    previousScale!=tree.Root.StretchTransform.Scale)
            {
                // Godot reports changes to the rendered viewport as well as the logical canvas.
                // Let handlers query the new stretch after a fixed-canvas window resize.
                tree.Root.EmitSizeChanged();
            }
        }
        RefreshHover(force:true);
    }
    private static void SetStretch(Window window,CanvasSurface surface,WindowPixels pixels)
    {
        var native=surface.Transform;
        window.StretchTransform=new(pixels.ToPoints(native.X),pixels.ToPoints(native.Y),pixels.ToPoints(native.Origin));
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
