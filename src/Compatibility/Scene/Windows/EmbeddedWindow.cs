namespace Godot;

public partial class Window
{
    private const int FallbackHeaderHeight=25;
    private Vector2I _embeddedSize=new(256,192),_embeddedPosition;
    private string _embeddedTitle="";
    private bool _embeddedVisible=true,_borderless;
    private WindowFrame? _body;
    private Control? _header;
    private Label? _title;
    private Button? _close;
    private TextureButton? _closeIcon;
    private readonly LabelSettings _titleStyle=new();
    private (Vector2 Pointer,Vector2I Position)? _drag;
    private int HeaderHeight=>Math.Clamp(FindWindowConstant("title_height")??FallbackHeaderHeight,0,4096);

    internal int FrameHeaderHeight=>Borderless?0:HeaderHeight;
    public bool ManagedEmbedded=>_body is not null;
    public int EmbeddedLayer=>Tree?.EmbeddedLayer(this)??4_000;

    public bool Borderless
    {
        get=>_borderless;
        set
        {
            if(_borderless==value)return;
            _borderless=value;NativeBorderChanged?.Invoke(!value);
            if(value&&ManagedEmbedded)SetChromeVisibility(false,false);
            Control.InvalidateLayout(this);
        }
    }
    public virtual bool Visible
    {
        get=>_embeddedVisible;
        set
        {
            if(value==_embeddedVisible)return;
            _embeddedVisible=value;
            if(!value)Tree?.NotifyGuiBranchUnavailable(this);
            if(_embeddedVisible!=value)return;
            NativeVisibilityChanged?.Invoke(value);
            if(_embeddedVisible!=value)return;
            if(value)Raise();else
            {
                RemoveEmbedded();
                var focus=Tree?.Root.GuiGetFocusOwner();
                if(focus is not null&&IsAncestorOf(focus))focus.ReleaseFocus();
            }
            if(_embeddedVisible!=value)return;
            if(ManagedEmbedded||UsesNativeSurface)RefreshContentVisibility();
            Control.InvalidateLayout(this);Tree?.Changed();VisibilityChanged?.Invoke();
        }
    }
    public virtual event Action? VisibilityChanged;
    public virtual void Show()=>Visible=true;
    public virtual void Hide()=>Visible=false;
    public virtual void Popup(Rect2I rect=default)
    {
        if(rect!=default){Size=rect.Size;Position=rect.Position;}
        Show();Raise();
    }
    public void PopupOnParent(Rect2I parentRect)
    {
        if(!IsEmbedded()&&Parent?.GetWindow() is {} parent)
            parentRect=new(parentRect.Position+parent.Position,parentRect.Size);
        Popup(parentRect);
    }
    public virtual void PopupCentered(Vector2I minSize=default)
    {
        if(minSize!=default)Size=minSize;
        if(UsesNativeSurface&&Parent?.GetWindow()?.Backend is {} owner)
        {
            var screen=owner.UsableRect(owner.Screen);
            Position=screen.Position+(screen.Size-Size)/2;
        }
        else
        {
            var host=Parent?.GetViewport()?.GetVisibleRect().Size??default;
            Position=((Vector2I)host-Size)/2;
        }
        Show();Raise();
    }
    public void Raise()
    {
        if(!Visible)return;
        if(ManagedEmbedded)Tree?.RaiseEmbedded(this);
        else NativeRaiseRequested?.Invoke();
    }

    private void SetEmbeddedSize(Vector2I size)
    {
        if(size.X<1||size.Y<1)throw new ArgumentOutOfRangeException(nameof(size));
        if(_embeddedSize==size)return;
        _embeddedSize=size.Max(MinSize);Control.InvalidateLayout(this);EmitSizeChanged();
    }
    private void SetEmbeddedPosition(Vector2I position)
    {
        if(_embeddedPosition==position)return;
        _embeddedPosition=position;Control.InvalidateLayout(this);
    }
    private void SetEmbeddedTitle(string title)
    {
        _embeddedTitle=title;
        if(_title is {} label)label.Text=title;
    }
    internal void PrepareEmbedded(SceneTree tree)
    {
        if(this is AcceptDialog or FileDialog or PopupPanel||this==tree.Root||UsesNativeSurface)return;
        if(!ManagedEmbedded)
        {
            _body=new(this);
            _header=new(){Name="TitleBar",FocusMode=Control.FocusModeEnum.None,MouseFilter=Control.MouseFilterEnum.Stop};
            _title=new(){Name="WindowTitle",Text=Title,MouseFilter=Control.MouseFilterEnum.Ignore,LabelSettings=_titleStyle,
                ClipText=true,MaxLinesVisible=1,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            _close=new(){Name="CloseFallback",Text="X",FocusMode=Control.FocusModeEnum.None};
            _closeIcon=new(){Name="CloseIcon",FocusMode=Control.FocusModeEnum.None};
            SetChromeVisibility(!Borderless,false);
            AddChild(_body,@internal:InternalMode.Front);
            AddChild(_header,@internal:InternalMode.Back);
            AddChild(_title,@internal:InternalMode.Back);
            AddChild(_close,@internal:InternalMode.Back);
            AddChild(_closeIcon,@internal:InternalMode.Back);
            _header.GuiInput+=MoveByTitle;
            _close.Pressed+=RequestClose;
            _closeIcon.Pressed+=RequestClose;
        }
    }
    internal void RemoveEmbedded()
    {
        _drag=null;EndManualResize();
        if(ManagedEmbedded)Tree?.RemoveEmbedded(this);
    }
    private void ClearEmbeddedChrome()
    {
        RemoveEmbedded();
        _body?.Free();_header?.Free();_title?.Free();_close?.Free();_closeIcon?.Free();
        _body=null;_header=null;_title=null;_close=null;_closeIcon=null;
    }
    private void MoveByTitle(InputEvent input)
    {
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} button)
            _drag=button.Pressed?(button.GlobalPosition,Position):null;
        else if(input is InputEventMouseMotion move&&_drag is {} drag)
        {
            if((move.ButtonMask&MouseButtonMask.Left)==0){_drag=null;return;}
            var delta=move.GlobalPosition-drag.Pointer;
            Position=drag.Position+new Vector2I((int)MathF.Round(delta.X),(int)MathF.Round(delta.Y));
        }
    }
    internal void ArrangeWindow(Action<Control,Vector2,Vector2> place,Action<Node,Vector2> layout)
    {
        if(!Visible)return;
        Vector2 size=new(Size.X,Size.Y);
        place(_body!,Vector2.Zero,size);
        int height=FrameHeaderHeight;
        FrameStyle=Borderless?null:(!HasFocus()?FindWindowStyle("embedded_unfocused_border"):null)??FindWindowStyle("embedded_border");
        if(height>0)
        {
            var icon=GetThemeIcon("close");
            SetChromeVisibility(true,icon is not null);
            _titleStyle.Font=FindWindowFont("title_font");
            _title!.Visible=_titleStyle.Font is not null;
            _titleStyle.FontSize=Math.Clamp(GetThemeFontSize("title_font_size"),6,128);
            _titleStyle.FontColor=GetThemeColor("title_color");
            _titleStyle.OutlineColor=GetThemeColor("title_outline_modulate");
            _titleStyle.OutlineSize=Math.Clamp(GetThemeConstant("title_outline_size"),0,32);
            var captionInset=FrameStyle?.GetMargin(Side.Left)??0;
            place(_header!,new(0,-height),new(Size.X,height));
            float closeLeft;
            if(icon is not null)
            {
                _closeIcon!.TextureNormal=icon;
                _closeIcon.TexturePressed=GetThemeIcon("close_pressed");
                var iconSize=icon.GetSize();
                closeLeft=Size.X-(FindWindowConstant("close_h_offset")??(int)iconSize.X);
                var y=-(FindWindowConstant("close_v_offset")??(height+(int)iconSize.Y)/2);
                place(_closeIcon,new(closeLeft,y),iconSize);
            }
            else
            {
                closeLeft=Math.Max(0,Size.X-height);
                place(_close!,new(closeLeft,-height),new(Size.X-closeLeft,height));
            }
            place(_title!,new(captionInset,-height),new(Math.Max(0,closeLeft-captionInset),height));
        }
        else SetChromeVisibility(false,false);
        foreach(var child in GetChildren())layout(child,size);
    }
    private void SetChromeVisibility(bool visible,bool icon)
    {
        _header!.Visible=visible;if(!visible)_title!.Visible=false;
        _close!.Visible=visible&&!icon;_closeIcon!.Visible=visible&&icon;
    }
    internal bool IsWindowFrame(Node branch)=>ReferenceEquals(branch,_body);
    internal UiRect EmbeddedClip(Node branch)
    {
        var top=ReferenceEquals(branch,_header)||ReferenceEquals(branch,_title)||
            ReferenceEquals(branch,_close)||ReferenceEquals(branch,_closeIcon)?FrameHeaderHeight:0;
        return new(Position.X,Position.Y-top,Size.X,Size.Y+top);
    }

}

internal sealed class WindowFrame(Window window):Control
{
    internal Window Window=>window;
}
