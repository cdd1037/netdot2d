namespace Godot;

public readonly record struct Rect2I(Vector2I Position,Vector2I Size)
{
    public Rect2I(int x,int y,int w,int h):this(new(x,y),new(w,h)){}
    public Vector2I End=>Position+Size;
    public Vector2I GetCenter()=>Position+Size/2;
    public bool HasArea()=>Size.X>0&&Size.Y>0;
    public bool HasPoint(Vector2I point)=>point.X>=Position.X&&point.Y>=Position.Y&&point.X<End.X&&point.Y<End.Y;
    public static implicit operator Rect2(Rect2I r)=>new(r.Position,r.Size);
}

public interface IWindowBackend
{
    string Driver {get;}
    string Title {get;set;}
    Vector2I Size {get;set;}
    Vector2I Position {get;set;}
    Vector2I DecoratedSize {get;}
    Vector2I DecoratedPosition {get;}
    Window.ModeEnum Mode {get;set;}
    bool Focused {get;}
    int Id {get;}
    int Screen {get;}
    int ScreenFrom(Rect2I rect);
    Rect2I UsableRect(int screen);
    float ScreenScale(int screen);
    nint NativeHandle {get;}
    void SetMinimumSize(Vector2I size){}
    void SetResizable(bool enabled){}
    void SetFocusable(bool enabled){}
    void Raise(){}
    Vector2 GlobalMousePosition=>default;
    void WarpMouse(Vector2 at){}
    void SetIcon(Image image){}
    bool SetMouseMode(Input.MouseModeEnum mode);
    bool SetCursor(Input.CursorShape shape)=>true;
    bool SetCustomCursor(Texture2D? texture,Input.CursorShape shape,Vector2I hotspot)=>false;
    string ClipboardText {get=>"";set{}}

}

public partial class Window:Viewport
{
    public enum ModeEnum { Windowed,Minimized,Maximized,Fullscreen,ExclusiveFullscreen }
    public enum ContentScaleModeEnum { Disabled,CanvasItems,Viewport }
    public enum ContentScaleAspectEnum { Ignore,Keep,KeepWidth,KeepHeight,Expand }
    public enum ContentScaleStretchEnum { Fractional,Integer }
    private ContentScaleStretchEnum _contentScaleStretch;
    public ContentScaleStretchEnum ContentScaleStretch
    {
        get=>_contentScaleStretch;
        set
        {
            if(value is not (ContentScaleStretchEnum.Fractional or ContentScaleStretchEnum.Integer))throw new ArgumentOutOfRangeException(nameof(value));
            if(_contentScaleStretch!=value)
            {
                _contentScaleStretch=value;
                _scaleFactor=NormalizeScaleFactor(_scaleFactor);
                ContentScaleChanged?.Invoke();
            }
        }
    }
    private ContentScaleModeEnum _contentScaleMode;
    private ContentScaleAspectEnum _contentScaleAspect;
    private Vector2I _contentScaleSize;
    internal long LayoutRevision;
    internal event Action? ContentScaleChanged;
    public event Action? DpiChanged;
    public event Action<InputEvent>? WindowInput;
    public static class SignalName { public const string CloseRequested="close_requested"; }
    private float _scaleFactor=1,_reportedDpiScale=1;
    private bool _unresizable,_unfocusable,_forceNative;
    private Vector2I _minSize;
    private bool _exclusive,_transient;
    public bool Exclusive
    {get=>_exclusive;set{if(_exclusive!=value){_exclusive=value;NativeRelationshipChanged?.Invoke();}}}
    public bool Transient
    {get=>_transient;set{if(_transient!=value){_transient=value;NativeRelationshipChanged?.Invoke();}}}
    public bool PopupWindow {get;set;}
    public bool TransparentBg {get;set;}
    private bool _transparent;
    public bool Transparent
    {
        get=>_transparent;
        set
        {
            if(_transparent==value)return;
            if(Backend is not null)throw new NotSupportedException("native window transparency must be set before showing the window");
            _transparent=value;
        }
    }
    public bool ForceNative
    {
        get=>_forceNative;
        set
        {
            if(_forceNative==value)return;
            if(Tree is {} tree&&this!=tree.Root&&this is not (FileDialog or AcceptDialog or PopupPanel))
            {
                bool useNative=value||!tree.Root.GuiEmbedSubwindows;
                if(useNative!=UsesNativeSurface)
                {
                    if(Visible||GetChildCount()!=0)throw new NotSupportedException("changing a window surface requires a hidden, empty window");

                    if(useNative)
                    {
                        ClearEmbeddedChrome();
                        UsesNativeSurface=true;SurfaceViewport=this;
                        tree.NativeWindowEntered?.Invoke(this);
                    }
                    else
                    {
                        tree.NativeWindowExited?.Invoke(this);
                        UsesNativeSurface=false;SurfaceViewport=Parent?.SurfaceViewport??tree.Root;
                        PrepareEmbedded(tree);
                    }
                    tree.Changed();
                }
            }
            _forceNative=value;
        }
    }
    public bool Unresizable
    {get=>_unresizable;set{if(_unresizable!=value){Backend?.SetResizable(!value);_unresizable=value;}}}
    public bool Unfocusable
    {get=>_unfocusable;set{if(_unfocusable!=value){Backend?.SetFocusable(!value);_unfocusable=value;}}}
    public Vector2I MinSize
    {
        get=>_minSize;
        set
        {
            if(value.X<0||value.Y<0)throw new ArgumentOutOfRangeException(nameof(value));
            Backend?.SetMinimumSize(value);_minSize=value;
        }
    }
    public float ContentScaleFactor
    {
        get=>_scaleFactor;
        set
        {
            if(!float.IsFinite(value)||value<=0)throw new ArgumentOutOfRangeException(nameof(value));
            value=NormalizeScaleFactor(value);
            if(_scaleFactor!=value){_scaleFactor=value;ContentScaleChanged?.Invoke();}
        }
    }
    private float NormalizeScaleFactor(float value)=>ContentScaleStretch==ContentScaleStretchEnum.Integer?MathF.Max(1,MathF.Floor(value)):value;
    internal Transform2D StretchTransform {get;set;}=Transform2D.Identity;
    public Transform2D GetStretchTransform()=>StretchTransform with {Origin=default};
    internal void UpdateDpi(float scale)
    {
        if(_reportedDpiScale==scale)return;
        _reportedDpiScale=scale;DpiChanged?.Invoke();
    }
    public Vector2I GetPositionWithDecorations()=>Backend?.DecoratedPosition??Position-new Vector2I(0,FrameHeaderHeight);
    public Vector2I GetSizeWithDecorations()=>Backend?.DecoratedSize??Size+new Vector2I(0,FrameHeaderHeight);
    private (Vector2 Mouse,Vector2I Window)? _manualDrag;
    private (Vector2 Mouse,Vector2I Position,Vector2I Size,DisplayServer.WindowResizeEdge Edge)? _manualResize;
    public void StartDrag()
    {
        if(!Visible)return;
        EndManualResize();
        if(Backend is {} native)_manualDrag=(native.GlobalMousePosition,Position);
        else if(ManagedEmbedded&&Tree is {} tree)_manualDrag=(tree.Root.MousePosition,Position);
    }
    public void StartResize(DisplayServer.WindowResizeEdge edge)
    {
        if(edge is <DisplayServer.WindowResizeEdge.TopLeft or >DisplayServer.WindowResizeEdge.BottomRight)
            throw new ArgumentOutOfRangeException(nameof(edge));
        if(!Visible||Unresizable||Mode!=ModeEnum.Windowed)return;
        if(Backend is {} native)_manualResize=(native.GlobalMousePosition,Position,Size,edge);
        else if(ManagedEmbedded&&Tree is {} tree)
        {
            tree.ResizingEmbeddedWindow?.EndManualResize();
            tree.ResizingEmbeddedWindow=this;
            _manualResize=(tree.Root.MousePosition,Position,Size,edge);
        }
        else return;
        _manualDrag=null;
    }
    private void EndManualResize()
    {
        _manualResize=null;
        if(Tree is {} tree&&tree.ResizingEmbeddedWindow==this)tree.ResizingEmbeddedWindow=null;
    }
    private void UpdateManualResize(InputEvent input)
    {
        if(_manualResize is not {} resize||input is not InputEventMouse mouse)return;
        if(!Visible||Unresizable||Mode!=ModeEnum.Windowed||(mouse.ButtonMask&MouseButtonMask.Left)==0)
        {EndManualResize();return;}
        if(mouse is not InputEventMouseMotion)return;
        var global=Backend?.GlobalMousePosition??Tree?.Root.MousePosition??mouse.GlobalPosition;
        var d=(Vector2I)(global-resize.Mouse).Round();
        var min=MinSize.Max(new Vector2I(1,1));
        var (x,y)=resize.Position;
        var (w,h)=resize.Size;
        switch(resize.Edge)
        {
            case DisplayServer.WindowResizeEdge.TopLeft or DisplayServer.WindowResizeEdge.Left or DisplayServer.WindowResizeEdge.BottomLeft:
                var nextW=Math.Max(min.X,w-d.X);x+=w-nextW;w=nextW;break;
            case DisplayServer.WindowResizeEdge.TopRight or DisplayServer.WindowResizeEdge.Right or DisplayServer.WindowResizeEdge.BottomRight:
                w=Math.Max(min.X,w+d.X);break;
        }
        switch(resize.Edge)
        {
            case DisplayServer.WindowResizeEdge.TopLeft or DisplayServer.WindowResizeEdge.Top or DisplayServer.WindowResizeEdge.TopRight:
                var nextH=Math.Max(min.Y,h-d.Y);y+=h-nextH;h=nextH;break;
            case DisplayServer.WindowResizeEdge.BottomLeft or DisplayServer.WindowResizeEdge.Bottom or DisplayServer.WindowResizeEdge.BottomRight:
                h=Math.Max(min.Y,h+d.Y);break;
        }
        Vector2I size=new(w,h), position=new(x,y);
        if(Size!=size)Size=size;
        if(Position!=position)Position=position;
    }
    internal void DispatchWindowInput(InputEvent input)
    {
        UpdateManualResize(input);
        if(_manualDrag is {} drag&&input is InputEventMouse mouse)
        {
            if((mouse.ButtonMask&MouseButtonMask.Left)==0)_manualDrag=null;
            else if(mouse is InputEventMouseMotion)
            {
                var global=Backend?.GlobalMousePosition??Tree?.Root.MousePosition??mouse.GlobalPosition;
                Position=drag.Window+(Vector2I)(global-drag.Mouse).Round();
            }
        }
        WindowInput?.Invoke(input);
    }
    public ContentScaleModeEnum ContentScaleMode
    {
        get=>_contentScaleMode;
        set
        {
            if(value is not (ContentScaleModeEnum.Disabled or ContentScaleModeEnum.CanvasItems))
                throw new NotSupportedException($"Desktop content scale mode {value}");
            if(_contentScaleMode!=value){_contentScaleMode=value;ContentScaleChanged?.Invoke();}
        }
    }
    public ContentScaleAspectEnum ContentScaleAspect
    {
        get=>_contentScaleAspect;
        set
        {
            if(value is not (ContentScaleAspectEnum.Ignore or ContentScaleAspectEnum.Keep or ContentScaleAspectEnum.KeepWidth or ContentScaleAspectEnum.KeepHeight or ContentScaleAspectEnum.Expand))
                throw new NotSupportedException($"Desktop content scale aspect {value}");
            if(_contentScaleAspect!=value){_contentScaleAspect=value;ContentScaleChanged?.Invoke();}
        }
    }
    public Vector2I ContentScaleSize
    {
        get=>_contentScaleSize;
        set
        {
            if(value.X is <0 or >16384||value.Y is <0 or >16384||((value.X==0)!=(value.Y==0)))
                throw new ArgumentOutOfRangeException(nameof(value));
            if(_contentScaleSize!=value){_contentScaleSize=value;ContentScaleChanged?.Invoke();}
        }
    }
    public IWindowBackend? Backend {get;set;}
    public bool GuiEmbedSubwindows {get;internal set;}=true;
    internal void RefreshContentVisibility()
    {
        Refresh(this);
        static void Refresh(Node branch)
        {
            foreach(var child in branch.Children)
            {
                if(child is CanvasItem item)item.PrepareVisibility();
                Refresh(child);
            }
        }
    }

    internal void RestoreModalFocus(Control? focus,ref Control? returnFocus,bool restore)
    {
        if(focus is not null&&IsAncestorOf(focus))focus.ReleaseFocus();
        var target=returnFocus;returnFocus=null;
        if(restore&&target?.IsInsideTree()==true&&target.IsVisibleInTree())target.GrabFocus();
    }

    internal bool UsesNativeSurface {get;set;}
    // Set by the surface host; Size continues to describe native window points.
    internal Vector2? NativeCanvasSize {get;set;}
    internal Action<bool>? NativeVisibilityChanged {get;set;}
    internal Action? NativeRelationshipChanged {get;set;}
    internal Action<bool>? NativeBorderChanged {get;set;}
    internal Action? NativeRaiseRequested {get;set;}
    public event Action? MouseEntered,MouseExited,FocusEntered,FocusExited,CloseRequested;
    public virtual Vector2I Size
    {
        get=>Backend?.Size??(Tree?.Root==this?new((int)Tree.ViewportSize.X,(int)Tree.ViewportSize.Y):_embeddedSize);
        set{if(Backend is {} b)b.Size=value;else SetEmbeddedSize(value);}
    }
    public virtual Vector2I Position {get=>Backend?.Position??_embeddedPosition;set{if(Backend is {} b)b.Position=value;else SetEmbeddedPosition(value);}}
    public virtual string Title {get=>Backend?.Title??_embeddedTitle;set{if(Backend is {} b)b.Title=value;else SetEmbeddedTitle(value);}}
    public bool FullscreenShortcutEnabled {get;set;}
    private ModeEnum _previousFullscreenMode;
    internal void ToggleFullscreen()
    {
        if(Mode is ModeEnum.Fullscreen or ModeEnum.ExclusiveFullscreen)Mode=_previousFullscreenMode;
        else{_previousFullscreenMode=Mode;Mode=ModeEnum.Fullscreen;}
    }
    public ModeEnum Mode {get=>Backend?.Mode??ModeEnum.Windowed;set{if(Backend is {} b)b.Mode=value;}}
    public int CurrentScreen
    {
        get=>Backend?.Screen??0;
        set
        {
            if(Backend is not {} backend||value==backend.Screen)return;
            var desired=backend.UsableRect(value);
            if(!desired.HasArea())throw new ArgumentOutOfRangeException(nameof(value));
            Position+=desired.Position-backend.UsableRect(backend.Screen).Position;
        }
    }
    public int GetWindowId()=>Backend?.Id??0;
    public virtual bool IsEmbedded()=>ManagedEmbedded;
    public bool HasFocus()=>!Unfocusable&&Tree?.ActivePopup?.FocusWindow!=this&&(ManagedEmbedded?Tree?.FocusedEmbeddedWindow==this:Backend?.Focused==true);
    public void GrabFocus()
    {
        if(!Visible||Unfocusable)return;
        if(ManagedEmbedded)Raise();else Backend?.Raise();
    }
    internal void ApplyNativeFlags()
    {
        if(Backend is not {} backend)return;
        if(MinSize!=default)backend.SetMinimumSize(MinSize);
        if(Unresizable)backend.SetResizable(false);
        if(Unfocusable)backend.SetFocusable(false);
    }
    protected override bool DispatchGeneratedSignal(string name,object?[] args)
    {
        if(name==SignalName.CloseRequested&&args.Length==0){NotifyCloseRequested();return true;}
        return base.DispatchGeneratedSignal(name,args);
    }
    public Input.CursorShape CurrentCursorShape {get;private set;}
    public void SetCursorShape(Input.CursorShape shape)=>ApplyCursorShape(shape,force:false);
    internal bool ApplyCursorShape(Input.CursorShape shape,bool force)
    {
        if(!force&&shape==CurrentCursorShape)return true;
        if(Backend?.SetCursor(shape)==false)return false;
        CurrentCursorShape=shape;
        return true;
    }
    public Input.MouseModeEnum MouseMode {get;private set;}
    public void SetMouseMode(Input.MouseModeEnum mode)
    {
        if(MouseMode!=mode&&Backend?.SetMouseMode(mode)==true)MouseMode=mode;
    }
    public void NotifyMouse(bool entered)
    {
        if(entered)MouseEntered?.Invoke();else MouseExited?.Invoke();
    }
    public void NotifyFocus(bool entered)
    {
        Tree?.NotifyWindowFocus(this,entered);
        if(entered)FocusEntered?.Invoke();else{_manualDrag=null;EndManualResize();FocusExited?.Invoke();}
    }
    protected void NotifyCloseRequested()=>CloseRequested?.Invoke();
    public virtual void RequestClose()
    {
        NotifyCloseRequested();
        if(Tree?.Root==this&&Tree.AutoAcceptQuit&&!Tree.QuitRequested)Tree.Quit();
    }
}

public static class DisplayServer
{
    public enum WindowResizeEdge { TopLeft,Top,TopRight,Left,Right,BottomLeft,Bottom,BottomRight }
    public enum HandleType { DisplayHandle,WindowHandle,WindowView,OpenGLContext,EglDisplay,EglConfig }
    private static IWindowBackend? Backend=>SceneTree.Active?.Root.Backend;
    private static IWindowBackend? AtWindow(int id)=>Backend is {} b&&(id==0||id==b.Id)?b:null;
    public static string GetName()=>Backend?.Driver??"headless";
    public static string ClipboardGet()=>Backend?.ClipboardText??SceneTree.Active?.ClipboardText??"";
    public static void ClipboardSet(string text)
    {
        if(Backend is {} backend)backend.ClipboardText=text;
        else if(SceneTree.Active is {} tree)tree.ClipboardText=text;
    }
    public static Rect2I ScreenGetUsableRect(int screen=-1)=>Backend?.UsableRect(screen)??default;
    public static float ScreenGetScale(int screen=-1)=>Backend?.ScreenScale(screen)??1;
    public static int ScreenGetDpi(int screen=-1)=>(int)MathF.Round(ScreenGetScale(screen)*96);
    public static Vector2I MouseGetPosition()=>(Vector2I)(Backend?.GlobalMousePosition??default);
    public static int GetWindowAtScreenPosition(Vector2I position)
    {
        var tree=SceneTree.Active;
        if(tree is null)return -1;
        for(int i=tree.Root.Children.Count-1;i>=0;i--)
        {
            var found=Find(tree.Root.Children[i]);
            if(found>=0)return found;
        }
        return In(tree.Root)?tree.Root.GetWindowId():-1;
        int Find(Node node)
        {
            for(int i=node.Children.Count-1;i>=0;i--)
            {int found=Find(node.Children[i]);if(found>=0)return found;}
            return node is Window win&&In(win)?win.GetWindowId():-1;
        }
        bool In(Window win)=>win.Visible&&win.Backend is {} backend&&new Rect2I(backend.DecoratedPosition,backend.DecoratedSize).HasPoint(position);
    }
    public static void SetIcon(Image image)=>Backend?.SetIcon(image);
    public static int GetScreenFromRect(Rect2 rect)=>GetScreenFromRect(new Rect2I((Vector2I)rect.Position,(Vector2I)rect.Size));
    public static int GetScreenFromRect(Rect2I rect)=>Backend?.ScreenFrom(rect)??-1;
    public static Vector2I WindowGetSizeWithDecorations(int windowId=0)=>AtWindow(windowId)?.DecoratedSize??default;
    public static Vector2I WindowGetPositionWithDecorations(int windowId=0)=>AtWindow(windowId)?.DecoratedPosition??default;
    public static long WindowGetNativeHandle(HandleType handleType,int windowId=0)=>
        handleType==HandleType.WindowHandle?AtWindow(windowId)?.NativeHandle??0:0;
}

public static class OS
{
    public static Error ShellOpen(string path)
    {
        if(Uri.TryCreate(path,UriKind.Absolute,out var uri)&&uri.IsFile)path=uri.LocalPath;
        if(!Path.IsPathFullyQualified(path)||(!Directory.Exists(path)&&!File.Exists(path)))return Error.FileNotFound;
        try
        {
            using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});
            return Error.Ok;
        }
        catch(System.ComponentModel.Win32Exception){return Error.CantOpen;}
        catch(InvalidOperationException){return Error.CantOpen;}
    }
    public static string[] GetSystemFonts()=>SystemFontCatalog.Families();
    public static string GetSystemFontPath(string fontName,bool bold=false,bool italic=false,int weight=400,int stretch=100)=>
        SystemFontCatalog.Find(fontName,bold,italic,weight,stretch)?.Path??"";
    public enum SystemDir { Documents }
    private static string[] _engine=[],_user=[];
    public static void ConfigureArgs(string[] engine,string[] user){_engine=engine;_user=user;}
    public static string[] GetCmdlineArgs()=>_engine.ToArray();
    public static string[] GetCmdlineUserArgs()=>_user.ToArray();
    public static string GetName()=>OperatingSystem.IsWindows()?"Windows":OperatingSystem.IsMacOS()?"macOS":
        OperatingSystem.IsLinux()?"Linux":"Unknown";
    public static bool HasFeature(string name)=>name=="template"&&!ProjectSettings.IsDevelopment||name.Equals(GetName(),StringComparison.OrdinalIgnoreCase);
    public static string GetUserDataDir()=>ProjectSettings.GlobalizePath("user://");
    public static string[] GetGrantedPermissions()=>[];
    public static bool RequestPermission(string name)=>false;
    public static string GetExecutablePath()
    {
        string process=Environment.ProcessPath??"";
        if(Path.GetFileNameWithoutExtension(process).Equals("dotnet",StringComparison.OrdinalIgnoreCase)&&
            System.Reflection.Assembly.GetEntryAssembly()?.Location is {Length:>0} entry)return entry;
        return process;
    }
    public static string GetSystemDir(SystemDir dir)
    {
        if(dir!=SystemDir.Documents)throw new ArgumentOutOfRangeException(nameof(dir));
        var location=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return location.Length>0?location:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Documents");
    }
}
