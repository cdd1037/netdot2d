using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe class SdlWindow(nint host,Assets assets,Func<long> frame):IWindowBackend
{
    private readonly record struct State(Vector2I Position,Vector2I Size,Vector2I BorderStart,Vector2I BorderEnd,
        Window.ModeEnum Mode,bool Focus,int Id);
    private (Vector2I Size,long Frame)? _requestedSize;
    private Vector2I _minimumSize;
    private State Read()
    {
        var fields=stackalloc int[11];
        Gpu.s2_window_read(host,fields);
        var size=new Vector2I(fields[2],fields[3]);
        // Scripts can resize-and-center synchronously, while the renderer still
        // follows SDL's confirmed pixel extent. Don't keep a prediction if a WM
        // constrains or rejects the request.
        if(_requestedSize is {} request&&request.Frame==frame())size=request.Size;
        return new(new(fields[0],fields[1]),size,new(fields[4],fields[5]),new(fields[6],fields[7]),
            (Window.ModeEnum)fields[8],fields[9]!=0,fields[10]);
    }
    private int Apply(int op,int a,int b,string name)
    {
        int result=Gpu.s2_window_write(host,op,a,b);
        if(result==0)throw Gpu.Fail(name);
        return result;
    }
    public string Driver=>Gpu.String(Gpu.s2_window_string(host,0));
    public string Title
    {
        get=>Gpu.String(Gpu.s2_window_string(host,1));
        set{if(Gpu.s2_window_title(host,value)==0)throw Gpu.Fail("window title");}
    }
    public Vector2I Size
    {
        get=>Read().Size;
        set
        {
            if(value.X<1||value.Y<1)throw new ArgumentOutOfRangeException(nameof(value));
            int result=Apply(1,value.X,value.Y,"window size");
            _requestedSize=result==2?(value.Max(_minimumSize),frame()):null;
        }
    }
    public Vector2I Position {get=>Read().Position;set=>Apply(0,value.X,value.Y,"window position");}
    public Window.ModeEnum Mode
    {
        get=>Read().Mode;
        set
        {
            if(value is <Window.ModeEnum.Windowed or >Window.ModeEnum.ExclusiveFullscreen)
                throw new ArgumentOutOfRangeException(nameof(value));
            Apply(2,(int)value,0,"window mode");
            _requestedSize=null;
        }
    }
    public Vector2I DecoratedSize {get{var s=Read();return s.BorderStart+s.Size+s.BorderEnd;}}
    public Vector2I DecoratedPosition {get{var s=Read();return s.Position-s.BorderStart;}}
    public bool Focused=>Read().Focus;
    public int Id=>Read().Id;
    public int Screen=>Gpu.s2_window_screen(host,0,0,0,0,0);
    public int ScreenFrom(Rect2I rect)=>Gpu.s2_window_screen(host,1,rect.Position.X,rect.Position.Y,rect.Size.X,rect.Size.Y);
    public Rect2I UsableRect(int screen)
    {
        var rect=stackalloc int[4];Gpu.s2_window_screen_info(host,screen,rect);
        return new(rect[0],rect[1],rect[2],rect[3]);
    }
    public float ScreenScale(int screen)
    {
        var rect=stackalloc int[4];return Gpu.s2_window_screen_info(host,screen,rect);
    }
    public void SetMinimumSize(Vector2I size)
    {
        Apply(4,size.X,size.Y,"minimum window size");
        _minimumSize=size;
        _requestedSize=null;
    }
    public void SetResizable(bool enabled)=>Apply(5,enabled?1:0,0,"window resize policy");
    public void SetFocusable(bool enabled)=>Apply(6,enabled?1:0,0,"window focus policy");
    public void Raise()=>Apply(7,0,0,"raise window");
    internal void RestoreFocus()
    {
        // The focus hand-off is best-effort; OS focus events remain authoritative.
        if(Driver!="x11"||Gpu.s2_window_write(host,9,0,0)==0)Gpu.s2_window_write(host,7,0,0);
    }
    public bool SetRelationship(nint owner,bool modal)=>Gpu.s2_child_relationship(host,owner,modal?1:0)!=0;
    public Vector2 GlobalMousePosition
    {
        get{float* point=stackalloc float[2];Gpu.s2_global_mouse(point);return new(point[0],point[1]);}
    }
    public void WarpMouse(Vector2 at)=>Gpu.s2_warp_mouse(host,at.X,at.Y);
    public void SetIcon(Image image)
    {
        var data=image.CopyRgba();
        fixed(byte* rgba=data)
            if(Gpu.s2_window_icon(host,image.GetWidth(),image.GetHeight(),rgba)==0)GD.PushWarning("Could not set window icon.");
    }
    public nint NativeHandle=>Gpu.s2_window_handle(host);
    public string ClipboardText
    {
        get
        {
            nint text=Gpu.s2_clipboard_get();
            if(text==0)return "";
            try{return Gpu.String(text);}finally{Gpu.s2_clipboard_free(text);}
        }
        set{if(Gpu.s2_clipboard_set(value)==0)throw Gpu.Fail("clipboard");}
    }
    public bool SetCursor(Input.CursorShape shape)=>Gpu.s2_cursor_shape(host,(int)shape)!=0;
    public bool SetCustomCursor(Texture2D? texture,Input.CursorShape shape,Vector2I hotspot)
    {
        if(texture is null)return Gpu.s2_cursor_texture(host,(int)shape,null,0,0,0,0)!=0;
        int w=texture.GetWidth(),h=texture.GetHeight();
        if(w is <1 or >256||h is <1 or >256)return false;
        var rgba=assets.CursorPixels(texture);
        fixed(byte* p=rgba)return Gpu.s2_cursor_texture(host,(int)shape,p,w,h,hotspot.X,hotspot.Y)!=0;
    }
    public bool SetMouseMode(Input.MouseModeEnum mode)=>
        mode is >=Input.MouseModeEnum.Visible and <=Input.MouseModeEnum.ConfinedHidden&&
        Gpu.s2_window_write(host,3,(int)mode,0)!=0;
}
