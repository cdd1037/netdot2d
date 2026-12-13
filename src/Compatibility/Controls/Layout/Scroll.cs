namespace Godot;

public class Container : Control
{
    public void QueueSort()=>InvalidateLayout();
    public event Action? SortChildren;
    internal void NotifySortChildren()=>SortChildren?.Invoke();
}

public readonly record struct UiRect(float X,float Y,float Width,float Height)
{
    public float Right=>X+Width;
    public float Bottom=>Y+Height;
    public bool Empty=>Width<=0||Height<=0;
    public bool Contains(float x,float y)=>x>=X&&y>=Y&&x<Right&&y<Bottom;
    public UiRect Intersect(UiRect r)
    {
        float x=MathF.Max(X,r.X),y=MathF.Max(Y,r.Y);
        return new(x,y,MathF.Max(0,MathF.Min(Right,r.Right)-x),MathF.Max(0,MathF.Min(Bottom,r.Bottom)-y));
    }
}
internal static class ScrollbarLayout
{
    internal static float Margin(Control owner,string name,float fallback)=>
        owner.FindThemeConstant(name) is >=0 and var value?value:fallback;

    internal static Rect2 Bounds(Control owner,Rect2 panel)
    {
        float left=Margin(owner,"scrollbar_margin_left",panel.Position.X);
        float top=Margin(owner,"scrollbar_margin_top",panel.Position.Y);
        float right=Margin(owner,"scrollbar_margin_right",owner.Size.X-panel.End.X);
        float bottom=Margin(owner,"scrollbar_margin_bottom",owner.Size.Y-panel.End.Y);
        return new(left,top,Math.Max(0,owner.Size.X-left-right),Math.Max(0,owner.Size.Y-top-bottom));
    }
}

internal enum ScrollPart { None, Decrement, Increment, BeforeGrab, Grab, AfterGrab }

public class ScrollBar : Range
{
    protected ScrollBar(){Step=0;}
    public bool Vertical=>this is VScrollBar;
    public double CustomStep {get;set;}=-1;
    public double ScrollLimit=>Math.Max(MinValue,MaxValue-Page);
    public StyleBox? StyleOverride(string name)=>FindStyleBox(name);
    private static readonly StyleBoxFlat TrackH=Flat(new(.1f,.1f,.1f,.6f),0,4);
    private static readonly StyleBoxFlat TrackV=Flat(new(.1f,.1f,.1f,.6f),4,0);
    private static readonly StyleBoxFlat NormalGrab=Flat(new(1,1,1,.4f),4,4);
    private static readonly StyleBoxFlat HighlightGrab=Flat(new(1,1,1,.75f),4,4);
    private static readonly StyleBoxFlat PressedGrab=Flat(new(.75f,.75f,.75f,.75f),4,4);

    private static StyleBoxFlat Flat(Color tint,int horizontal,int vertical)=>new()
    {
        BgColor=tint,ContentMarginLeft=horizontal,ContentMarginRight=horizontal,
        ContentMarginTop=vertical,ContentMarginBottom=vertical,
        CornerRadiusTopLeft=10,CornerRadiusTopRight=10,CornerRadiusBottomLeft=10,CornerRadiusBottomRight=10,
        AntiAliasingSize=1
    };
    private StyleBox Track=>StyleOverride("scroll")??(Vertical?TrackV:TrackH);
    internal StyleBox TrackStyle=> (HasVisibleFocus()?StyleOverride("scroll_focus"):null)??Track;
    internal StyleBox GrabStyle(bool pressed,bool hot)=>
        (pressed?StyleOverride("grabber_pressed"):hot?StyleOverride("grabber_highlight"):null)
        ??StyleOverride("grabber")??(pressed?PressedGrab:hot?HighlightGrab:NormalGrab);
    public float Axis(Vector2 v)=>Vertical?v.Y:v.X;
    public float ArrowLength(bool increment)=>Axis(FindThemeIcon(increment?"increment":"decrement")?.GetSize()??default);
    internal int CrossPadding(bool end)=>Math.Max(0,GetThemeConstant(Vertical?
        end?"padding_right":"padding_left":end?"padding_bottom":"padding_top"));
    internal bool ManagedByOwner {get;init;}
    internal float Thickness=>CrossSize;
    internal void Place(Rect2 bounds)
    {
        SetLayoutPosition(bounds.Position);SetLayoutSize(bounds.Size);
    }
    internal float? ThemedCrossSize
    {
        get
        {
            if(StyleOverride("scroll") is null&&ArrowLength(false)==0&&ArrowLength(true)==0&&
                CrossPadding(false)==0&&CrossPadding(true)==0)return null;
            return CrossSize;
        }
    }
    private float Cross(Vector2 v)=>Vertical?v.X:v.Y;
    private float CrossSize=>Math.Max(Cross(Track.GetMinimumSize()),
        Cross(FindThemeIcon("increment")?.GetSize()??default))+CrossPadding(false)+CrossPadding(true);
    internal ScrollPart PartAt(Vector2 point)
    {
        if(!new Rect2(Vector2.Zero,Size).HasPoint(point))return ScrollPart.None;
        float at=Axis(point);
        if(at<ArrowLength(false))return ScrollPart.Decrement;
        if(at>=Axis(Size)-ArrowLength(true))return ScrollPart.Increment;
        if(at<GrabberStart)return ScrollPart.BeforeGrab;
        if(at>=GrabberStart+GrabberLength)return ScrollPart.AfterGrab;
        return ScrollPart.Grab;
    }
    internal Texture2D? ArrowIcon(ScrollPart part,ScrollPart hovered,ScrollPart pressed)
    {
        string key=part==ScrollPart.Increment?"increment":"decrement";
        var normal=FindThemeIcon(key);
        if(normal is null)return null;
        return (pressed==part?FindThemeIcon(key+"_pressed"):null)??
            (hovered==part?FindThemeIcon(key+"_highlight"):null)??normal;
    }
    internal double StepFor(ScrollPart part)
    {
        double step=CustomStep>=0?CustomStep:Step;
        double page=Page>0?Page:(MaxValue-MinValue)/16;
        return part switch
        {
            ScrollPart.Decrement=>-step,ScrollPart.Increment=>step,
            ScrollPart.BeforeGrab=>-page,ScrollPart.AfterGrab=>page,_=>0
        };
    }
    public float ScrollMargin=>Track.GetMargin(Vertical?Side.Top:Side.Left);
    public float GrabberMinimum=>Axis((StyleOverride("grabber")??NormalGrab).GetMinimumSize());
    public float TrackArea=>MathF.Max(0,Axis(Size)-ArrowLength(false)-ArrowLength(true)-
        Axis(Track.GetMinimumSize())-GrabberMinimum);
    public float GrabberStart=>ArrowLength(false)+ScrollMargin+TrackArea*(float)Ratio;
    public float GrabberLength=>MaxValue>MinValue?GrabberMinimum+TrackArea*(float)Math.Clamp(Page/(MaxValue-MinValue),0,1):0;
    internal Rect2 TrackRect=>AxisRect(ArrowLength(false),MathF.Max(0,Axis(Size)-ArrowLength(false)-ArrowLength(true)));
    internal Rect2 GrabberRect=>AxisRect(GrabberStart,GrabberLength,CrossPadding(false),CrossPadding(true));
    private Rect2 AxisRect(float start,float length,int before=0,int after=0)
    {
        float cross=Math.Max(0,Cross(Size)-before-after);
        return Vertical?new(before,start,cross,length):new(start,before,length,cross);
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            float along=ArrowLength(false)+ArrowLength(true)+Axis(Track.GetMinimumSize())+GrabberMinimum;
            return Vertical?new(CrossSize,along):new(along,CrossSize);
        }
    }
}
public class VScrollBar:ScrollBar;
public class HScrollBar:ScrollBar;

public class ScrollContainer:Container
{
    public enum ScrollMode { Disabled,Auto,ShowAlways,ShowNever,Reserve,MaximizeFirst }
    private readonly HScrollBar _h=new(){Visible=false,Step=.01};
    private readonly VScrollBar _v=new(){Visible=false,Step=.01};
    private ScrollMode _horizontal=ScrollMode.Auto,_vertical=ScrollMode.Auto;
    private int _beforeX,_beforeY;
    private bool _laidOut,_arranging;
    private int _requestedX,_requestedY;
    private int? _deferredX,_deferredY;
    public static class PropertyName
    {
        public const string ScrollHorizontal="scroll_horizontal",ScrollVertical="scroll_vertical";
    }
    public void SetDeferred(StringName property,Variant value)
    {
        bool horizontal=property.Value==PropertyName.ScrollHorizontal;
        if(!horizontal&&property.Value!=PropertyName.ScrollVertical)throw new NotSupportedException("not a scroll position property");
        if(value.VariantType!=Variant.Type.Int||value.AsInt64() is <int.MinValue or >int.MaxValue)
            throw new ArgumentException("scroll position must be representable as an integer",nameof(value));
        var owner=Tree??SceneTree.Active??throw new InvalidOperationException("no active scene tree");
        int offset=value.AsInt32();
        owner.Defer(()=>
        {
            if(IsFreed||IsQueuedForDeletion()||Tree!=owner)return;
            if(horizontal)_deferredX=offset;else _deferredY=offset;
            InvalidateLayout();
        });
    }
    public ScrollContainer()
    {
        ClipContents=true;
        _h.ThemeParent=_v.ThemeParent=this;
        _h.ValueChanged+=_=>ApplyOffset();
        _v.ValueChanged+=_=>ApplyOffset();
    }
    public ScrollMode HorizontalScrollMode {get=>_horizontal;set{if(_horizontal!=value){_horizontal=value;InvalidateLayout();}}}
    public ScrollMode VerticalScrollMode {get=>_vertical;set{if(_vertical!=value){_vertical=value;InvalidateLayout();}}}
    public int ScrollHorizontal {get=>_laidOut?(int)_h.Value:_requestedX;set{_requestedX=value;if(_laidOut)_h.Value=_horizontal==ScrollMode.Disabled?0:value;}}
    public int ScrollVertical {get=>_laidOut?(int)_v.Value:_requestedY;set{_requestedY=value;if(_laidOut)_v.Value=_vertical==ScrollMode.Disabled?0:value;}}
    public event Action? ScrollStarted,ScrollEnded;
    private bool _scrollGesture;
    internal void BeginScrollGesture()
    {
        if(_scrollGesture)return;
        _scrollGesture=true;NotifyScroll(this,NotificationScrollBegin);ScrollStarted?.Invoke();
    }
    internal void EndScrollGesture()
    {
        if(!_scrollGesture)return;
        _scrollGesture=false;NotifyScroll(this,NotificationScrollEnd);ScrollEnded?.Invoke();
    }
    private static void NotifyScroll(Node node,int notification)
    {
        if(node is Control c)c._Notification(notification);
        foreach(var child in node.Children)if(child.GetParent()==node)NotifyScroll(child,notification);
    }
    private bool _drawFocusBorder;
    public bool DrawFocusBorder
    {
        get=>_drawFocusBorder;
        set{if(_drawFocusBorder!=value){_drawFocusBorder=value;InvalidateLayout();}}
    }
    internal StyleBox? ScrollPanelStyle=>FindStyleBox("panel");
    internal StyleBox? ScrollFocusStyle=>DrawFocusBorder?FindStyleBox("focus"):null;
    internal bool DrawScrollFocus=>DrawFocusBorder&&(HasFocus()||GetViewport()?.GuiGetFocusOwner() is {} focused&&IsAncestorOf(focused));
    private (float Left,float Top,float Right,float Bottom) ContentMargins
    {
        get
        {
            var panel=ScrollPanelStyle;var focus=ScrollFocusStyle;
            float Margin(Side side)=>Math.Max(panel?.GetMargin(side)??0,focus?.GetMargin(side)??0);
            return (Margin(Side.Left),Margin(Side.Top),Margin(Side.Right),Margin(Side.Bottom));
        }
    }
    internal Vector2 PanelMinimum
    {
        get{var m=ContentMargins;return new(m.Left+m.Right,m.Top+m.Bottom);}
    }
    internal Rect2 ViewBox
    {
        get
        {
            var m=ContentMargins;
            return new(m.Left,m.Top,Math.Max(0,Size.X-m.Left-m.Right),Math.Max(0,Size.Y-m.Top-m.Bottom));
        }
    }
    public bool FollowFocus {get;set;}
    public bool ScrollHorizontalByDefault {get;set;}
    public double ScrollHorizontalCustomStep {get=>_h.CustomStep;set=>_h.CustomStep=value;}
    public double ScrollVerticalCustomStep {get=>_v.CustomStep;set=>_v.CustomStep=value;}
    public HScrollBar GetHScrollBar()=>_h;
    public VScrollBar GetVScrollBar()=>_v;
    public Vector2 ViewSize {get;private set;}
    public const float DefaultScrollbarThickness=8;
    private float _hThickness=DefaultScrollbarThickness,_vThickness=DefaultScrollbarThickness;
    public float HThickness {get=>_h.ThemedCrossSize??_hThickness;set{_hThickness=value;InvalidateLayout();}}
    public float VThickness {get=>_v.ThemedCrossSize??_vThickness;set{_vThickness=value;InvalidateLayout();}}
    private float _hSeparation,_vSeparation;
    public float HSeparation
    {
        get=>FindThemeConstant("scrollbar_h_separation") is {} value?value:_hSeparation;
        set{if(_hSeparation!=value){_hSeparation=value;InvalidateLayout();}}
    }
    public float VSeparation
    {
        get=>FindThemeConstant("scrollbar_v_separation") is {} value?value:_vSeparation;
        set{if(_vSeparation!=value){_vSeparation=value;InvalidateLayout();}}
    }
    public UiRect ViewRect
    {
        get
        {
            var origin=GlobalPosition+ViewBox.Position;
            return new(origin.X,origin.Y,ViewSize.X,ViewSize.Y);
        }
    }
    private (float Left,float Top,float Right,float Bottom) BarMargins
    {
        get
        {
            var m=ContentMargins;
            float Margin(string key,float fallback)=>ScrollbarLayout.Margin(this,key,fallback);
            return (Margin("scrollbar_margin_left",m.Left),Margin("scrollbar_margin_top",m.Top),
                Margin("scrollbar_margin_right",m.Right),Margin("scrollbar_margin_bottom",ScrollPanelStyle?.GetMargin(Side.Bottom)??0));
        }
    }
    public UiRect BarRect(bool vertical)
    {
        var p=GlobalPosition;var m=BarMargins;
        return vertical?
            new(p.X+Size.X-m.Right-VThickness,p.Y+m.Top,VThickness,Math.Max(0,Size.Y-m.Top-m.Bottom-(_h.Visible?HThickness:0))):
            new(p.X+m.Left,p.Y+Size.Y-m.Bottom-HThickness,Math.Max(0,Size.X-m.Left-m.Right-(_v.Visible?VThickness:0)),HThickness);
    }
    internal static bool Shows(ScrollMode mode,float content,float viewport)=>mode==ScrollMode.ShowAlways||
        (mode is ScrollMode.Auto or ScrollMode.Reserve or ScrollMode.MaximizeFirst)&&content>viewport;
    internal void SetExtents(Vector2 content)
    {
        int targetX=_deferredX??ScrollHorizontal,targetY=_deferredY??ScrollVertical;
        _deferredX=_deferredY=null;
        _arranging=true;
        var box=ViewBox;
        var panel=ContentMargins;var bars=BarMargins;
        float widthUsed=Math.Max(0,VThickness+HSeparation+Math.Max(0,bars.Right-panel.Right));
        float heightUsed=Math.Max(0,HThickness+VSeparation+Math.Max(0,bars.Bottom-panel.Bottom));
        bool reserveH=_horizontal==ScrollMode.Reserve,reserveV=_vertical==ScrollMode.Reserve;
        bool hVisible=Shows(_horizontal,content.X,box.Size.X-(reserveV?widthUsed:0));
        bool vVisible=Shows(_vertical,content.Y,box.Size.Y-(reserveH||hVisible?heightUsed:0));
        hVisible|=Shows(_horizontal,content.X,box.Size.X-(reserveV||vVisible?widthUsed:0));
        _h.Visible=hVisible;_v.Visible=vVisible;
        var hBar=BarRect(false);var vBar=BarRect(true);
        _h.SetLayoutSize(new(hBar.Width,hBar.Height));_v.SetLayoutSize(new(vBar.Width,vBar.Height));
        ViewSize=new(Math.Max(0,box.Size.X-(vVisible||reserveV?widthUsed:0)),
            Math.Max(0,box.Size.Y-(hVisible||reserveH?heightUsed:0)));
        _h.MaxValue=content.X;_h.Page=ViewSize.X;
        _v.MaxValue=content.Y;_v.Page=ViewSize.Y;
        _laidOut=true;
        ScrollHorizontal=targetX;ScrollVertical=targetY;
        _beforeX=ScrollHorizontal;_beforeY=ScrollVertical;
        _arranging=false;
    }
    private void ApplyOffset()
    {
        if(!_laidOut||_arranging)return;
        int x=ScrollHorizontal,y=ScrollVertical;
        foreach(var node in Children)if(node is Control c&&c.Visible)
            c.SetLayoutPosition(c.Position-new Vector2(x-_beforeX,y-_beforeY));
        _beforeX=x;_beforeY=y;
    }
    public bool ScrollWheel(double horizontal,double vertical,bool shift)
    {
        bool preferH=ScrollHorizontalByDefault!=shift;
        bool hVisible=_h.Visible||_horizontal==ScrollMode.ShowNever;
        bool vVisible=_v.Visible||_vertical==ScrollMode.ShowNever;
        if(vertical!=0)
        {
            if((preferH&&_horizontal!=ScrollMode.Disabled)||!vVisible)
                return MoveWheel(false,-vertical);
            return MoveWheel(true,-vertical);
        }
        if(horizontal!=0)
        {
            if((preferH&&_vertical!=ScrollMode.Disabled)||!hVisible)
                return MoveWheel(true,horizontal);
            return MoveWheel(false,horizontal);
        }
        return false;
    }
    private bool MoveWheel(bool vertical,double amount)
    {
        if((vertical?_vertical:_horizontal)==ScrollMode.Disabled)return false;
        ScrollBar b=vertical?_v:_h;
        double before=b.Value;b.Value+=amount*b.Page/8;
        if(before==b.Value)return false;
        if(!_scrollGesture){BeginScrollGesture();EndScrollGesture();}
        return true;
    }
    public void EnsureControlVisible(Control control)
    {
        UiRect? target=control.Bounds;
        bool ancestor=false;
        for(var n=control.Parent;n is not null;n=n.Parent)
        {
            if(n==this){ancestor=true;break;}
            if(n is ScrollContainer sc)target=target?.Intersect(sc.ViewRect);
            else if(n is Control {ClipContents:true} c)target=target?.Intersect(c.Bounds);
        }
        if(!ancestor||target is not {} rect||rect.Empty)return;
        var view=ViewRect;
        static float Delta(float begin,float end,float span)=>
            end-begin<span?(begin<0?begin:MathF.Max(0,end-span)):(begin>0?begin:MathF.Min(0,end-span));
        ScrollHorizontal+=(int)MathF.Round(Delta(rect.X-view.X,rect.Right-view.X,view.Width));
        ScrollVertical+=(int)MathF.Round(Delta(rect.Y-view.Y,rect.Bottom-view.Y,view.Height));
    }
}
