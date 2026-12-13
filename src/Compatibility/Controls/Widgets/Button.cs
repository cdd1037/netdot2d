namespace Godot;

public class Button:BaseButton
{
    private string _text="";
    private static readonly string[] ButtonStates=["normal","hover","pressed","hover_pressed","disabled"];
    private bool _clipText;
    private TextServer.OverrunBehavior _overrun;
    public bool ClipText {get=>_clipText;set{if(value!=_clipText){_clipText=value;InvalidateLayout();QueueRedraw();}}}
    public TextServer.OverrunBehavior TextOverrunBehavior {get=>_overrun;set{if(value!=_overrun){_overrun=value;InvalidateLayout();QueueRedraw();}}}
    private TextServer.AutowrapMode _autowrap;
    public TextServer.AutowrapMode AutowrapMode
    {
        get=>_autowrap;
        set{if(_autowrap!=value){_autowrap=value;InvalidateLayout();QueueRedraw();}}
    }
    public string Language {get;set;}="";
    public bool HasThemeCaption=>!UsesHostCaption||UsesThemedText||AutowrapMode!=TextServer.AutowrapMode.Off||
        ClipText||TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming||GetThemeConstant("outline_size")>0;
    internal virtual bool UsesHostCaption=>true;
    protected virtual float CaptionRightReserve=>0;
    protected virtual Vector2 CaptionFallbackPadding=>new(6,6);
    public string Text {get=>_text;set{if(_text!=value){_text=value;InvalidateLayout();QueueRedraw();}}}
    private HorizontalAlignment _alignment=HorizontalAlignment.Center;
    public HorizontalAlignment Alignment {get=>_alignment;set{if(_alignment!=value){_alignment=value;QueueRedraw();}}}
    public bool Flat {get;set;}
    private Texture2D? _icon;
    private bool _expandIcon;
    public Texture2D? Icon {get=>_icon;set{if(_icon!=value){_icon=value;InvalidateLayout();QueueRedraw();}}}
    internal Texture2D? ResolvedIcon=>_icon??FindThemeIcon("icon");
    public bool ExpandIcon {get=>_expandIcon;set{if(_expandIcon!=value){_expandIcon=value;InvalidateLayout();QueueRedraw();}}}
    private HorizontalAlignment _iconAlignment;
    public HorizontalAlignment IconAlignment {get=>_iconAlignment;set{if(_iconAlignment!=value){_iconAlignment=value;InvalidateLayout();QueueRedraw();}}}
    private string IndicatorName(bool pressed)=>this is CheckBox&&ButtonGroup is not null?
        pressed?"radio_checked":"radio_unchecked":pressed?"checked":"unchecked";
    internal Texture2D? IndicatorIcon(bool pressed)
    {
        string normal=IndicatorName(pressed);
        return (Disabled?FindThemeIcon(normal+"_disabled"):null)??FindThemeIcon(normal);
    }
    private static readonly string[] BoxIndicators=["checked","unchecked","checked_disabled","unchecked_disabled",
        "radio_checked","radio_unchecked","radio_checked_disabled","radio_unchecked_disabled"];
    internal Vector2 IndicatorSize
    {
        get
        {
            Vector2 size=default;
            if(this is CheckBox)
            {
                foreach(string name in BoxIndicators)Grow(FindThemeIcon(name));
            }
            else if(this is CheckButton)
            {
                Grow(IndicatorIcon(true));Grow(IndicatorIcon(false));
            }
            return FitIndicator(size);
            void Grow(Texture2D? icon)
            {
                if(icon is not null)size=new(MathF.Max(size.X,icon.GetWidth()),MathF.Max(size.Y,icon.GetHeight()));
            }
        }
    }
    internal Vector2 FitIndicator(Vector2 size)
    {
        int cap=GetThemeConstant("icon_max_width");
        return cap>0&&size.X>cap?size*(cap/size.X):size;
    }
    public Vector2 CaptionIndicatorReserve
    {
        get
        {
            if(this is not (CheckBox or CheckButton))return default;
            float width=IndicatorSize.X;
            float gap=Text.Length>0?Math.Max(0,FindThemeConstant("h_separation")??4):0;
            return this switch {CheckBox=>new(width>0?width+gap:18,0),CheckButton=>new(0,width>0?width+gap:30),_=>default};
        }
    }
    public StyleBox? StyleOverride(string state)=>FindStyleBox(state);
    public Vector2 FitIcon(Vector2 available)
    {
        if(ResolvedIcon is not {} texture)return default;
        var raw=texture.GetSize();
        if(raw.X<=0||raw.Y<=0)return default;
        float fit=_expandIcon?MathF.Min(available.X/raw.X,available.Y/raw.Y):1;
        int maxWidth=GetThemeConstant("icon_max_width");
        if(maxWidth>0)fit=MathF.Min(fit,maxWidth/raw.X);
        return new(MathF.Round(raw.X*fit,MidpointRounding.AwayFromZero),MathF.Round(raw.Y*fit,MidpointRounding.AwayFromZero));
    }
    public Color IconTint(string state)
    {
        if(FindThemeColor("icon_"+state+"_color") is {} color)return color;
        return state=="disabled"?new Color(1,1,1,.4f):Colors.White;
    }
    public Vector2 CaptionIconInsets(Vector2 available)
    {
        if(Text.Length==0||IconAlignment==HorizontalAlignment.Center)return default;
        var icon=FitIcon(available);
        if(icon.X<=0||icon.Y<=0)return default;
        float inset=icon.X+Math.Max(0,FindThemeConstant("h_separation")??4);
        return IconAlignment==HorizontalAlignment.Right?new(0,inset):new(inset,0);
    }
    protected virtual Vector2 UnstyledButtonPadding=>default;
    private Vector2? _measuredButtonPadding;
    private bool AlignToLargestStylebox=>GetThemeConstant("align_to_largest_stylebox")!=0;
    public Button()
    {
        MouseEntered+=DrawStateChanged;
        MouseExited+=DrawStateChanged;
        FocusEntered+=QueueRedraw;
        FocusExited+=QueueRedraw;
    }
    protected override void DrawStateChanged()
    {
        base.DrawStateChanged();
        if(Tree is not null&&!AlignToLargestStylebox&&_measuredButtonPadding is {} measured
           && (CurrentButtonStyle?.GetMinimumSize()??UnstyledButtonPadding)!=measured)InvalidateLayout();
    }
    private string DrawRole=>GetDrawMode() switch
    {
        DrawMode.Disabled=>"disabled",DrawMode.Pressed=>"pressed",DrawMode.Hover=>"hover",
        DrawMode.HoverPressed=>"hover_pressed",_=>"normal"
    };
    internal string InkRole
    {
        get
        {
            string role=DrawRole;
            return role=="normal"&&HasVisibleFocus()?"focus":role;
        }
    }
    protected Color CaptionColor
    {
        get
        {
            string role=InkRole;
            return (role=="normal"?null:FindThemeColor("font_"+role+"_color"))??
                (role=="disabled"?new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
        }
    }
    public StyleBox? CurrentButtonStyle
    {
        get
        {
            string role=DrawRole;
            return FindStyleBox(role)??(role=="hover_pressed"?FindStyleBox("pressed"):null)??FindStyleBox("normal");
        }
    }
    private (Vector2 Offset,Vector2 Padding)? StyledButtonInsets()
    {
        if(!AlignToLargestStylebox)
        {
            var style=CurrentButtonStyle;
            return style is null?null:(style.GetOffset(),style.GetMinimumSize());
        }
        float left=0,top=0,right=0,bottom=0;bool styled=false;
        foreach(string state in ButtonStates)
            if(FindStyleBox(state) is {} style)
            {
                left=MathF.Max(left,style.GetMargin(Side.Left));
                top=MathF.Max(top,style.GetMargin(Side.Top));
                right=MathF.Max(right,style.GetMargin(Side.Right));
                bottom=MathF.Max(bottom,style.GetMargin(Side.Bottom));
                styled=true;
            }
        return styled?(new(left,top),new(left+right,top+bottom)):null;
    }
    protected Vector2 ButtonPadding
    {
        get
        {
            var value=StyledButtonInsets()?.Padding??UnstyledButtonPadding;
            _measuredButtonPadding=value;
            return value;
        }
    }
    public Rect2 ButtonContentArea(Vector2 unstyledPadding)
    {
        var (offset,padding)=StyledButtonInsets()??(unstyledPadding/2,unstyledPadding);
        return new(offset,Size-padding);
    }
    // Caption layout is independent of whether the runtime or the control draws it.
    protected Vector2 MeasureButtonContent(string caption,Texture2D? texture)
    {
        var text=Vector2.Zero;
        if(caption.Length>0&&FindThemeFont() is {} font)
        {
            int px=GetThemeFontSize("font_size");
            text=font.GetStringSize(caption.Replace('\n',' ').Replace('\r',' '),fontSize:px);
        }
        if(ClipText||TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming||AutowrapMode!=TextServer.AutowrapMode.Off)text.X=0;
        if(!ExpandIcon&&texture is not null)
        {
            var icon=FitIndicator(texture.GetSize());
            text=new(IconAlignment==HorizontalAlignment.Center?MathF.Max(text.X,icon.X):
                text.X+icon.X+(caption.Length>0?Math.Max(0,FindThemeConstant("h_separation")??4):0),MathF.Max(text.Y,icon.Y));
        }
        var reserve=CaptionIndicatorReserve;
        return new(text.X+reserve.X+reserve.Y,MathF.Max(text.Y,IndicatorSize.Y));
    }
    internal override Vector2 Intrinsic=>ButtonPadding+MeasureButtonContent(Text,ResolvedIcon);
    internal override void DrawBuiltIn()
    {
        if(!HasThemeCaption||Text.Length==0||FindThemeFont() is not {} font)return;
        var content=ButtonContentArea(CaptionFallbackPadding);
        var offset=content.Position;
        var available=content.Size;
        available.X-=CaptionRightReserve;
        var reserve=CaptionIndicatorReserve+CaptionIconInsets(available);
        offset.X+=reserve.X;available.X-=reserve.X+reserve.Y;
        if(available.X<=0)return;
        int px=GetThemeFontSize("font_size");
        var flags=AutowrapMode switch
        {
            TextServer.AutowrapMode.Arbitrary=>TextServer.LineBreakFlag.GraphemeBound,
            TextServer.AutowrapMode.Word=>TextServer.LineBreakFlag.WordBound,
            _=>TextServer.LineBreakFlag.WordBound|TextServer.LineBreakFlag.Adaptive
        };
        var lines=AutowrapMode==TextServer.AutowrapMode.Off?
            [Text.Replace('\n',' ').Replace('\r',' ')]:
            TextParagraph.Wrap(Text,font,px,available.X,flags);
        float height=font.GetHeight(px);
        float baseline=offset.Y+MathF.Max(0,(available.Y-height*lines.Count)/2)+font.GetAscent(px);
        var ink=CaptionColor;
        var outline=TextOutline.Resolve(this);
        foreach(string line in lines)
        {
            var caption=CaptionFit.Trim(font,line,px,available.X,TextOverrunBehavior);
            var at=new Vector2(offset.X,baseline);
            outline.Draw(this,font,at,caption,px,ink,available.X,Alignment);
            baseline+=height;
        }
    }

}
