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
    private ContentScaleModeEnum _contentScaleMode;
    private ContentScaleAspectEnum _contentScaleAspect;
    private Vector2I _contentScaleSize;
    internal event Action? ContentScaleChanged;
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
            if(value is not (ContentScaleAspectEnum.Ignore or ContentScaleAspectEnum.Keep or ContentScaleAspectEnum.Expand))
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
    internal bool UsesNativeSurface {get;set;}
    internal Action<bool>? NativeVisibilityChanged {get;set;}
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
    public ModeEnum Mode {get=>Backend?.Mode??ModeEnum.Windowed;set{if(Backend is {} b)b.Mode=value;}}
    public int CurrentScreen=>Backend?.Screen??0;
    public int GetWindowId()=>Backend?.Id??0;
    public virtual bool IsEmbedded()=>ManagedEmbedded;
    public bool HasFocus()=>ManagedEmbedded?Tree?.FocusedEmbeddedWindow==this:Backend?.Focused==true;
    public Input.CursorShape CurrentCursorShape {get;private set;}
    public void SetCursorShape(Input.CursorShape shape)
    {
        if(shape==CurrentCursorShape)return;
        if(Backend?.SetCursor(shape)!=false)CurrentCursorShape=shape;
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
        if(entered)FocusEntered?.Invoke();else FocusExited?.Invoke();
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
    public static bool HasFeature(string name)=>name=="template"||name.Equals(GetName(),StringComparison.OrdinalIgnoreCase);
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
