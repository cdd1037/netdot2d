using Godot;
using NetDot2D.Pack;
using System.Text;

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
    private CanvasSurface _surface;
    private WindowPixels _windowPixels=new(Vector2.One);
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
        _gpu=_rootGpu=Gpu.s2_open(pack.Width,pack.Height,live?1:0);
        if(_gpu==0)throw Gpu.Fail("open");
        _assets=new(_gpu,directory);
        try
        {
            Gpu.s2_window_extent(_gpu,out int pixelsX,out int pixelsY,out int pointsX,out int pointsY);
            ResizeOutput(pixelsX,pixelsY,pointsX,pointsY);
            Console.WriteLine($"GPU {Gpu.String(Gpu.s2_driver(_gpu))}");
            var records=pack.Nodes.Concat((pack.Scenes??new()).Values.SelectMany(n=>n)).ToArray();
            _white=_assets.CreateTexture(1,1,[255,255,255,255]);_assets.Program("default");
#if NETDOT2D_AUDIO
            AudioServer.Configure((pack.AudioBuses??[]).Select(b=>(b.Name,b.VolumeDb,b.Muted)));
            if(records.Any(n=>n.Audio is not null))_audio=new AudioHost(directory);
#else
            if(records.Any(n=>n.Audio is not null))throw new InvalidDataException("Audio pack requires the audio build");
#endif
            if(UsesText(pack,records))
            {
#if NETDOT2D_TEXT
                _text=new TextHost(_gpu,_assets,directory){RasterScale=_surface.TextScale};
#else
                throw new InvalidDataException("Label pack requires the text build");
#endif
            }
            _tree=new(path=>
            {
                if(path==pack.EntryScene)return new PackedScene(()=>BuildNodes(pack.Nodes));
                return pack.Scenes?.TryGetValue(path,out var nodes)==true?new PackedScene(()=>BuildNodes(nodes)):null;
            },path=>_assets.LoadNamed(pack.Textures,path),path=>_assets.LoadNamedShader(pack.Shaders,path)){ViewportSize=_surface.LogicalSize};
            _tree.Root.GuiEmbedSubwindows=pack.EmbedSubwindows;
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
                _audio??=new AudioHost(directory);
                if(live)_audio.Start();
                return _audio;
            };
#endif
            if(live)
            {
                _tree.Root.Backend=new SdlWindow(_gpu,_assets);
                _rootWindowId=(uint)_tree.Root.GetWindowId();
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
            _tree.NodeRemoved+=ReleaseTileOverrides;
            _tree.Root.ForceDragRequested=BeginForcedDrag;
            _tree.Root.HoveredControl=()=>HoveredIn(_tree.Root);
            _tree.Root.FocusOwner=()=>_mainFocus.Focused is { } c&&c.IsInsideTree()&&c.IsVisibleInTree()?c:null;
            _tree.PrepareAttach=_=>RefreshTree();
            _tree.Start(BuildNodes(pack.Nodes));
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
            (common.Caption is not null||common.Theme is not null||common.Overrides?.Any(o=>o.Kind=="font")==true));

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
        if(_tree.Root.GuiEmbedSubwindows)_mainFocus.Rebind(_nodes.OfType<Control>().Where(c=>c.ProspectiveViewport()==_tree.Root).ToArray());
        else
        {
            var focusGroups=_nodes.OfType<Control>().Where(c=>c.ProspectiveViewport() is not SubViewport).ToLookup(c=>c.NativeWindowOwner());
            _mainFocus.Rebind(focusGroups[null].ToArray());
            foreach(var child in _childWindows.Values.ToArray())child.Focus.Rebind(focusGroups[child.Node].ToArray());
        }
        if(_viewportNodes.Length>0)
        {
            var subControls=_nodes.OfType<Control>().ToLookup(c=>c.ProspectiveViewport() as SubViewport);
            foreach(var viewport in _viewportNodes)
            {
                viewport.InputFocus.Rebind(subControls[viewport].ToArray());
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
    public void Run(string? capture,string? audioCapture,bool uiCheck,bool textCheck,bool sceneCheck)
    {
        if(audioCapture is not null)
        {
#if NETDOT2D_AUDIO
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
                    _frames.Drain();
                    TickScene(1.0/60);
                    SyncInputLayout();
                }
                if(!_tree!.QuitRequested)throw new InvalidDataException("scene check did not finish");
            }
            else if(textCheck)
            {
#if NETDOT2D_TEXT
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
#if NETDOT2D_AUDIO
            _audio?.PumpSignals();
#endif
            int e;
            InChild(_keyboardChild,RefreshTextInput);
            while((e=Gpu.s2_poll_v9(_rootGpu,xy,code,out var utf8,out var windowId))!=0)
            {
                if(e==1)return;
                ChildWindow? child=null;
                if(windowId!=0&&windowId!=_rootWindowId&&!_childIds.TryGetValue(windowId,out child))continue;
                if(child is null)DispatchWindowEvent(e,null,xy,code,utf8);
                else InChild(child,()=>DispatchWindowEvent(e,child,xy,code,utf8));
                DrainReleasedWindows();
                if(_tree.QuitRequested)break;
            }
            if(_tree.QuitRequested)break;
            _frames.Drain();
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            double elapsed=(now-last)/(double)System.Diagnostics.Stopwatch.Frequency;
            TickScene(elapsed);
            if(_tree.Root.GuiIsDragging()&&!DragSourceIsAvailable())FinishGuiDrag();
            last=now;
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
            _tree.EmitPostDraw();
        }
    }
    private void DispatchWindowEvent(int e,ChildWindow? child,float* xy,int* code,nint utf8)
    {
        var tree=_tree!;
        var window=child?.Node??tree.Root;
        if(e==17){window.RequestClose();return;}
        if(e==18)
        {
            _keyboardChild=child;
            window.NotifyFocus(true);
            if(child is null){tree.NotifyWindowFocus(true);tree.NotifyApplicationFocus(true);}
            RefreshTextInput();return;
        }
        if(e==11)
        {
            ResetDevices();
            if(_keyboardChild==child)_keyboardChild=null;
            if(_textInputHost==_gpu)StopTextInput();
            window.NotifyFocus(false);
            if(child is null){tree.NotifyWindowFocus(false);tree.NotifyApplicationFocus(false);}
            return;
        }
        if(e==4)
        {
            if(child is null)ResizeOutput((int)xy[0],(int)xy[1],(int)xy[2],(int)xy[3]);
            else UpdateChildSize(child,(int)xy[0],(int)xy[1],(int)xy[2],(int)xy[3]);
            return;
        }
        if(e is 19 or 20)
        {
            if(ActiveTextEdit() is {} edit)
            {
                string text=utf8!=0?Gpu.String(utf8):"";
                if(e==19)edit.CommitText(text);else edit.SetPreedit(text,code[0],code[1]);
            }
            RefreshTextInput();return;
        }
        if(e is 2 or 3 or 12 or 13 or 15)
        {
            if(_pointerChild!=child){ClearHover();_pointerChild=child;}
            var point=WindowToCanvas(new(xy[0],xy[1]));
            if(e is 2 or 3)MouseButtonEvent((MouseButton)code[0],e==2,point,code[2],doubleClick:code[1]==2);
            else if(e==12)MouseMotion(point,_windowPixels.ToPixels(new(xy[2],xy[3])),code[2]);
            else if(e==13)
            {
                if(xy[2]!=0)MouseWheel(xy[2]>0?MouseButton.WheelRight:MouseButton.WheelLeft,point,code[2],Math.Abs(xy[2]));
                if(xy[3]!=0)MouseWheel(xy[3]>0?MouseButton.WheelUp:MouseButton.WheelDown,point,code[2],Math.Abs(xy[3]));
            }
            else{TrackHover(new(xy[0],xy[1]));window.NotifyMouse(true);}
        }
        else if(e==16){if(_pointerChild==child)ClearHover();window.NotifyMouse(false);}
        else if(e is 9 or 10)DispatchKey(code[0],code[1],code[2],(uint)code[3],e==9);
        if(_keyboardChild==child)RefreshTextInput();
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
    public void Capture(string capture)
    {
        SyncInputLayout();
        var data=new byte[4*_width*_height];
        PaintOffscreenViewports();
        fixed(byte* b=data)Paint(b);
        _tree?.EmitPostDraw();
        using var file=File.Create(capture);
        file.Write(Encoding.ASCII.GetBytes($"P6\n{_width} {_height}\n255\n"));
        byte[] rgb=new byte[3*_width*_height];
        for(int i=0,j=0;i<data.Length;i+=4,j+=3)
        {rgb[j]=data[i];rgb[j+1]=data[i+1];rgb[j+2]=data[i+2];}
        file.Write(rgb);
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
        _windowPixels=scale;
        _lastTextArea=null;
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
#if NETDOT2D_TEXT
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
