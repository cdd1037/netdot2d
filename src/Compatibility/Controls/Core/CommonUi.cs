namespace Godot;

public record struct Color(float R,float G,float B,float A=1)
{
    public static Color Color8(byte r,byte g,byte b,byte a=255)=>new(r/255f,g/255f,b/255f,a/255f);
    public readonly Color Lerp(Color other,float weight)=>new(
        Mathf.Lerp(R,other.R,weight),Mathf.Lerp(G,other.G,weight),Mathf.Lerp(B,other.B,weight),Mathf.Lerp(A,other.A,weight));
    public static Color operator *(Color a,Color b)=>new(a.R*b.R,a.G*b.G,a.B*b.B,a.A*b.A);
    public Color(Color color,float alpha):this(color.R,color.G,color.B,alpha){}
    public Color(string html):this(ParseHex(html),true){}
    private Color(uint rgba,bool _):this((rgba>>24)/255f,((rgba>>16)&255)/255f,((rgba>>8)&255)/255f,(rgba&255)/255f){}
    public readonly int R8=>Channel(R);
    public readonly int G8=>Channel(G);
    public readonly int B8=>Channel(B);
    public readonly int A8=>Channel(A);
    private static int Channel(float v)=>Math.Clamp((int)MathF.Floor(v*255+.5f),0,255);
    public static Color FromHtml(ReadOnlySpan<char> rgba)=>new(rgba.ToString());
    public static Color FromHsv(float hue,float saturation,float value,float alpha=1)
    {
        if(saturation==0)return new(value,value,value,alpha);
        float h=(hue-MathF.Floor(hue))*6;
        int i=(int)h;
        float f=h-i,p=value*(1-saturation),q=value*(1-saturation*f),t=value*(1-saturation*(1-f));
        return i switch{0=>new(value,t,p,alpha),1=>new(q,value,p,alpha),2=>new(p,value,t,alpha),
            3=>new(p,q,value,alpha),4=>new(t,p,value,alpha),_=>new(value,p,q,alpha)};
    }
    private static uint ParseHex(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hex=value.AsSpan();
        if(!hex.IsEmpty&&hex[0]=='#')hex=hex[1..];
        if(hex.Length is not (3 or 4 or 6 or 8)||!uint.TryParse(hex,System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture,out uint n))
            throw new FormatException("Color expects RGB or RGBA hexadecimal");
        if(hex.Length<=4)
        {
            uint expanded=0;
            for(int i=hex.Length-1;i>=0;i--)expanded=(expanded<<8)|(((n>>(4*i))&15)*17);
            n=expanded;
        }
        return hex.Length is 3 or 6?(n<<8)|255:n;
    }
}
public static class Colors
{
    public static Color White=>new(1,1,1);
    public static Color Black=>new(0,0,0);
    public static Color Transparent=>default;
    public static Color Red=>new(1,0,0);
    public static Color Green=>new(0,1,0);
    public static Color Blue=>new(0,0,1);
    public static Color LightGray=>new("d3d3d3");
    public static Color Gray=>new("bebebe");
    public static Color WebGray=>new("808080");
    public static Color DimGray=>new("696969");
    public static Color DarkGray=>new("a9a9a9");
    public static Color Silver=>new("c0c0c0");
    public static Color DarkBlue=>new("00008b");
    public static Color Plum=>new("dda0dd");
    public static Color LightSalmon=>new("ffa07a");
    public static Color CornflowerBlue=>new("6495ed");
    public static Color Gold=>new("ffd700");
    public static Color Magenta=>new("ff00ff");
    public static Color Orange=>new("ffa500");
    public static Color Yellow=>new("ffff00");
    public static Color OrangeRed=>new("ff4500");
    public static Color LightGreen=>new("90ee90");
}

public class ColorRect:Control { public Color Color {get;set;}=Colors.White; }
public class Panel:Control
{
    public Color Background {get;set;}=new(.18f,.18f,.18f);
    internal virtual StyleBox? PanelStyle=>FindStyleBox("panel");
}
public class TextureRect:Control
{
    public enum ExpandModeEnum { KeepSize,IgnoreSize,FitWidth,FitWidthProportional,FitHeight,FitHeightProportional }
    public enum StretchModeEnum { Scale,Tile,Keep,KeepCentered,KeepAspect,KeepAspectCentered,KeepAspectCovered }
    private Texture2D? _texture;
    public Texture2D? Texture {get=>_texture;set{if(_texture!=value){_texture=value;InvalidateLayout();}}}
    private ExpandModeEnum _expand;
    public ExpandModeEnum ExpandMode {get=>_expand;set{if(_expand!=value){_expand=value;InvalidateLayout();}}}
    public StretchModeEnum StretchMode {get;set;}
    public bool FlipH {get;set;}
    public bool FlipV {get;set;}
    internal override Vector2 Intrinsic=>ExpandMode==ExpandModeEnum.KeepSize&&Texture is {} t?new(t.GetWidth(),t.GetHeight()):default;
}
public class MarginContainer:Container
{
    private int _left,_top,_right,_bottom;
    internal override Vector2 Intrinsic=>Layout2D.MeasureLargestChild(this)+MarginSize;
    internal Vector2 MarginSize=>new(MarginLeft+MarginRight,MarginTop+MarginBottom);
    public int MarginLeft {get=>FindThemeConstant("margin_left")??_left;set{_left=value;InvalidateLayout();}}
    public int MarginTop {get=>FindThemeConstant("margin_top")??_top;set{_top=value;InvalidateLayout();}}
    public int MarginRight {get=>FindThemeConstant("margin_right")??_right;set{_right=value;InvalidateLayout();}}
    public int MarginBottom {get=>FindThemeConstant("margin_bottom")??_bottom;set{_bottom=value;InvalidateLayout();}}
}
public class CenterContainer:Container
{
    private bool _useTopLeft;
    public bool UseTopLeft {get=>_useTopLeft;set{if(_useTopLeft!=value){_useTopLeft=value;InvalidateLayout();}}}
    internal override Vector2 Intrinsic=>UseTopLeft?default:Layout2D.MeasureLargestChild(this);
}
public class GridContainer:Container
{
    internal override Vector2 Intrinsic=>Layout2D.MeasureGrid(this);
    private int _columns=1;
    public int Columns {get=>_columns;set{int n=Math.Clamp(value,1,1024);if(n!=_columns){_columns=n;InvalidateLayout();}}}
    private int _hSeparation=4,_vSeparation=4;
    public int HSeparation {get=>FindThemeConstant("h_separation")??_hSeparation;set{_hSeparation=value;InvalidateLayout();}}
    public int VSeparation {get=>FindThemeConstant("v_separation")??_vSeparation;set{_vSeparation=value;InvalidateLayout();}}
}

public class BaseButton:Control
{
    public BaseButton()=>FocusMode=FocusModeEnum.All;
    public enum ActionModeEnum { Press,Release }
    public enum DrawMode { Normal,Pressed,Hover,Disabled,HoverPressed }
    public bool KeepPressedOutside {get;set;}
    public DrawMode GetDrawMode()
    {
        if(Disabled)return DrawMode.Disabled;
        bool hovered=IsHovered(),latched=ToggleMode&&_pressed;
        if(!_momentary)return hovered?(latched?DrawMode.HoverPressed:DrawMode.Hover):(latched?DrawMode.Pressed:DrawMode.Normal);
        bool inside=!PressedByPointer||hovered||KeepPressedOutside;
        return inside!=latched?DrawMode.Pressed:DrawMode.Normal;
    }
    private bool _disabled,_toggle;
    public bool Disabled
    {
        get=>_disabled;
        set
        {
            if(_disabled==value)return;
            bool endPress=value&&_momentary;
            _disabled=value;
            if(value)
            {
                Tree?.NotifyGuiBranchUnavailable(this,SceneTree.GuiInterruption.ButtonDisabled);
                _momentary=false;PressedByPointer=false;
            }
            DrawStateChanged();
            // Disabling ends a held press even though it must not activate it.
            if(endPress)ButtonUp?.Invoke();
        }
    }
    public bool ToggleMode {get=>_toggle;set{if(_toggle!=value){_toggle=value;DrawStateChanged();}}}
    protected virtual void DrawStateChanged()=>QueueRedraw();
    public ActionModeEnum ActionMode {get;set;}=ActionModeEnum.Release;
    private bool _pressed,_momentary;
    private ButtonGroup? _group;
    public ButtonGroup? ButtonGroup
    {
        get=>_group;
        set
        {
            if(_group==value)return;
            _group?.Remove(this);_group=value;_group?.Add(this);
        }
    }
    public bool ButtonPressed
    {
        get=>ToggleMode?_pressed:_momentary;
        set
        {
            if(!ToggleMode||_pressed==value)return;
            _pressed=value;DrawStateChanged();
            if(value)_group?.Select(this);
            EmitToggled();
        }
    }
    private void EmitToggled(){if(!Disabled){_Toggled(_pressed);Toggled?.Invoke(_pressed);}}
    public bool IsPressed()=>ButtonPressed;
    public void SetPressedNoSignal(bool pressed){if(ToggleMode&&_pressed!=pressed){_pressed=pressed;DrawStateChanged();}}
    public new static class SignalName
    {
        public const string Pressed="pressed",MouseEntered=Control.SignalName.MouseEntered,MouseExited=Control.SignalName.MouseExited;
    }
    protected override bool DispatchGeneratedSignal(string name,object?[] args)
    {
        if(name==SignalName.Pressed&&args.Length==0){Pressed?.Invoke();return true;}
        return base.DispatchGeneratedSignal(name,args);
    }
    public event Action? ButtonDown,ButtonUp,Pressed;
    public event Action<bool>? Toggled;
    public virtual void _Pressed(){}
    public virtual void _Toggled(bool toggledOn){}
    protected bool PressedByPointer {get;private set;}
    public void EmitDown(bool pointer=false)
    {
        if(Disabled)return;
        PressedByPointer=pointer;_momentary=true;DrawStateChanged();
        ButtonDown?.Invoke();if(_momentary&&ActionMode==ActionModeEnum.Press)EmitPressed();
    }
    public void EmitUp(bool activate)
    {
        if(!_momentary)return;
        if(!Disabled&&activate&&ActionMode==ActionModeEnum.Release)EmitPressed();
        if(!_momentary)return; // Pressed may synchronously disable and end this press.
        _momentary=false;DrawStateChanged();
        if(!Disabled)ButtonUp?.Invoke();
    }
    internal void CancelPointerPress()
    {
        if(!_momentary||!PressedByPointer)return;
        PressedByPointer=false;_momentary=false;DrawStateChanged();
    }
    public void Press(){PressedByPointer=false;EmitPressed();}
    public void EmitPressed()
    {
        if(Disabled)return;
        if(ToggleMode)
        {
            _pressed=_group is {AllowUnpress:false}||!_pressed;DrawStateChanged();
            _group?.Select(this);
            EmitToggled();
        }
        _Pressed();Pressed?.Invoke();
    }
}

public class CheckButton:Button { public CheckButton(){ToggleMode=true;Alignment=HorizontalAlignment.Left;} }
public class CheckBox:Button { public CheckBox(){ToggleMode=true;Alignment=HorizontalAlignment.Left;} }

public class Range:Control
{
    private double _min,_max=100,_step=1,_page,_value;
    public event Action? Changed;
    private void NotifyRangeChanged(){if(!_blockSignals)Changed?.Invoke();}
    public double MinValue {get=>_min;set{if(!double.IsFinite(value)||_min==value)return;QueueRedraw();_min=value;if(_max<_min)_max=_min;Value=_value;NotifyRangeChanged();}}
    public double MaxValue {get=>_max;set{if(!double.IsFinite(value)||_max==value)return;QueueRedraw();_max=value;if(_min>_max)_min=_max;Value=_value;NotifyRangeChanged();}}
    public double Step {get=>_step;set { if(double.IsFinite(value)&&value>=0&&_step!=value){_step=value;NotifyRangeChanged();} }}
    public double Page {get=>_page;set {if(double.IsFinite(value)&&_page!=Math.Max(0,value)){_page=Math.Max(0,value);Value=_value;NotifyRangeChanged();}}}
    public bool Rounded {get;set;}
    public bool AllowGreater {get;set;}
    public bool AllowLesser {get;set;}
    public double Value {get=>_value;set=>Store(value,true);}
    public double Ratio
    {
        get=>_max>_min?Math.Clamp((_value-_min)/(_max-_min),0,1):1;
        set=>Value=_min+Math.Clamp(value,0,1)*(_max-_min);
    }
    private double Upper=>Math.Max(_min,_max-_page);
    public event Action<double>? ValueChanged;
    private bool _blockSignals;
    public bool IsBlockingSignals()=>_blockSignals;
    public void SetBlockSignals(bool enable)=>_blockSignals=enable;
    protected virtual void OnValueStored(){}
    protected void NotifyValueChanged(){if(!_blockSignals)ValueChanged?.Invoke(Value);}
    public void SetValueNoSignal(double value)=>Store(value,false);
    private void Store(double value,bool signal)
    {
        if(!double.IsFinite(value))return;
        if(_step>0)value=Math.Floor((value-_min)/_step+.5)*_step+_min;
        if(Rounded)value=Math.Round(value,MidpointRounding.AwayFromZero);
        if(!AllowGreater)value=Math.Min(value,Upper);
        if(!AllowLesser)value=Math.Max(value,_min);
        if(Math.Abs(value-_value)<=1e-9)return;
        _value=value;OnValueStored();if(signal)NotifyValueChanged();
    }
}
public class Slider(bool vertical=false):Range
{
    public bool Vertical {get;}=vertical;
    public bool Editable {get;set;}=true;
    public bool Scrollable {get;set;}=true;
    public enum TickPosition { BottomRight,TopLeft,Both,Center }
    public TickPosition TicksPosition {get;set;}
    public int TickCount {get;set;}
    public bool TicksOnBorders {get;set;}
    private bool _centerGrabber=true;
    public bool CenterGrabber {get=>FindThemeConstant("center_grabber") is {} center?center!=0:_centerGrabber;set=>_centerGrabber=value;}
    public float GrabberSpan {get;set;}=12;
    internal bool GrabberHighlighted=>Editable&&(IsHovered()||HasVisibleFocus());
    internal Texture2D? GrabberIcon(bool highlighted)=>FindThemeIcon(!Editable?"grabber_disabled":
        highlighted?"grabber_highlight":"grabber")??FindThemeIcon("grabber");
    internal Vector2 GrabberSize(Texture2D? icon)=>icon is not null?
        FitThemeIcon(icon,GetThemeConstant("grabber_max_size")):
        Vertical?new(Size.X,GrabberSpan):new(GrabberSpan,Size.Y);
    internal float GrabberAxis(Texture2D? icon)
    {
        var size=GrabberSize(icon);
        return Vertical?size.Y:size.X;
    }
    internal static Vector2 FitThemeIcon(Texture2D icon,int max)
    {
        var size=icon.GetSize();
        float extent=MathF.Max(size.X,size.Y);
        if(max>0&&extent>max)size*=max/extent;
        return new(MathF.Round(size.X,MidpointRounding.AwayFromZero),MathF.Round(size.Y,MidpointRounding.AwayFromZero));
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var track=FindStyleBox("slider")?.GetMinimumSize()??default;
            var grab=FindThemeIcon("grabber") is {} icon?GrabberSize(icon):default;
            return Vertical?new(MathF.Max(track.X,grab.X),track.Y):new(track.X,MathF.Max(track.Y,grab.Y));
        }
    }
    public event Action? DragStarted;
    public event Action<bool>? DragEnded;
    private double _startRatio,_dragRatio;
    private float _pressAt;
    public Slider():this(false){}
    private float Span=>Vertical?Size.Y:Size.X;
    private float _travel;
    private float Pointer(float x,float y)
    {
        var point=CanvasToLocal(new(x,y));
        return Vertical?point.Y:point.X;
    }
    public void BeginDrag(float x,float y)
    {
        _startRatio=Ratio;_pressAt=Pointer(x,y); DragStarted?.Invoke();
        float grab=CenterGrabber?0:GrabberAxis(GrabberIcon(GrabberHighlighted));
        _travel=Math.Max(1,Span-grab);
        double position=(_pressAt-grab*.5f)/_travel;
        double before=Value;
        Ratio=Vertical?1-position:position;_dragRatio=Ratio;
        if(before==Value)NotifyValueChanged();
    }
    public void MoveDrag(float x,float y)=>Ratio=_dragRatio+(Pointer(x,y)-_pressAt)/_travel*(Vertical?-1:1);
    public void EndDrag()=>DragEnded?.Invoke(Math.Abs(_startRatio-Ratio)>1e-6);
}
public class HSlider():Slider(false);
public class VSlider():Slider(true);
public class ProgressBar:Range
{
    public enum FillModeEnum { BeginToEnd,EndToBegin,TopToBottom,BottomToTop }
    public int FillMode {get;set;}
    private bool _showPercentage=true;
    public bool ShowPercentage
    {
        get=>_showPercentage;
        set{if(_showPercentage!=value){_showPercentage=value;InvalidateLayout();QueueRedraw();}}
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var background=FindStyleBox("background")?.GetMinimumSize()??default;
            var fill=FindStyleBox("fill")?.GetMinimumSize()??default;
            float height=ShowPercentage&&FindThemeFont() is {} font?
                background.Y+font.GetStringSize("100%",fontSize:GetThemeFontSize("font_size")).Y:1;
            return new(MathF.Max(1,MathF.Max(background.X,fill.X)),MathF.Max(height,MathF.Max(background.Y,fill.Y)));
        }
    }
    private bool _indeterminate;
    private double _progress;
    public bool Indeterminate {get=>_indeterminate;set{if(_indeterminate!=value){_indeterminate=value;_progress=0;RefreshFrameUpdates();QueueRedraw();}}}
    public ProgressBar()=>Step=.01;
    protected override void OnValueStored()=>QueueRedraw();
    internal override void DrawBuiltIn()
    {
        if(!ShowPercentage||Indeterminate||Size.X<=0||Size.Y<=0||FindThemeFont() is not {} font)return;
        int point=GetThemeFontSize("font_size");
        string caption=Math.Round(Ratio*100,MidpointRounding.AwayFromZero)
            .ToString(System.Globalization.CultureInfo.InvariantCulture)+"%";
        var baseline=new Vector2(0,MathF.Floor((Size.Y-font.GetHeight(point))*.5f)+font.GetAscent(point));
        if(GetThemeConstant("outline_size") is >0 and var outline)
            DrawStringOutline(font,baseline,caption,HorizontalAlignment.Center,Size.X,point,Math.Min(32,outline),
                GetThemeColor("font_outline_color"));
        DrawString(font,baseline,caption,HorizontalAlignment.Center,Size.X,point,GetThemeColor("font_color"));
    }
    internal override FrameWork InternalFrameWork=>Indeterminate?FrameWork.IdleInternal:FrameWork.None;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>AdvanceIndeterminate(delta);
    internal void AdvanceIndeterminate(double dt)
    {
        if(!Indeterminate||!IsVisibleInTree())return;
        float length=FillMode<2?Size.X:Size.Y,lengthFill=2*MathF.Min(Size.X,Size.Y);
        if(length<=0||lengthFill<=0)return;
        _progress+=dt*Math.Max(200,Math.Max(Size.X,Size.Y)*.5f);
        if(_progress>length+lengthFill)_progress=FillMode is 1 or 3?-lengthFill:0;
        QueueRedraw();
    }
    public Rect2 DeterminateFill(Vector2 minimum)
    {
        bool horizontal=FillMode<2;
        float limit=horizontal?Size.X:Size.Y;
        float margin=horizontal?minimum.X:minimum.Y;
        float available=limit-(int)margin;
        float fraction=(float)Ratio;
        float filled=MathF.Round(fraction*available,MidpointRounding.AwayFromZero);
        if(filled<=0)return default;
        float remaining=MathF.Round((1-fraction)*available,MidpointRounding.AwayFromZero);
        return FillMode switch
        {
            1=>new(remaining,0,filled+margin,Size.Y),
            2=>new(0,0,Size.X,filled+margin),
            3=>new(0,remaining,Size.X,filled+margin),
            _=>new(0,0,filled+margin,Size.Y)
        };
    }
    public Rect2 IndeterminateFill()
    {
        float width=2*MathF.Min(Size.X,Size.Y),progress=(float)_progress;
        Rect2 rect=FillMode switch
        {
            1=>new(Size.X-progress,0,width,Size.Y),
            2=>new(0,progress-width,Size.X,width),
            3=>new(0,Size.Y-progress,Size.X,width),
            _=>new(progress-width,0,width,Size.Y)
        };
        return new Rect2(Vector2.Zero,Size).Intersection(rect);
    }
}
