using System.Globalization;

namespace Godot;

/// <summary>A numeric range with an editable single-line value and separate step controls.</summary>
public class SpinBox:Range
{
    private enum Arrow { None,Up,Down }
    private readonly record struct Geometry(Rect2 Up,Rect2 Down,Rect2 Between,Rect2 FieldSeparator)
    {
        public Arrow At(Vector2 point)=>Up.HasPoint(point)?Arrow.Up:Down.HasPoint(point)?Arrow.Down:Arrow.None;
    }
    private int IconMaxWidth=>GetThemeConstant("icon_max_width");
    private int SideGap=>Math.Max(0,GetThemeConstant("field_and_buttons_separation"));
    private int ButtonsWidth
    {
        get
        {
            int width=GetThemeConstant("buttons_width");
            if(width<0||GetThemeConstant("set_min_buttons_width_from_icons")!=0)
            {
                int max=IconMaxWidth;
                Include(SpinBoxTheme.CombinedIcon);
                foreach(var keys in SpinBoxTheme.Buttons(true))Include(keys.Icon);
                foreach(var keys in SpinBoxTheme.Buttons(false))Include(keys.Icon);

                void Include(string key)
                {
                    if(FindThemeIcon(key) is not {} icon)return;
                    int iconWidth=icon.GetWidth();
                    width=Math.Max(width,max>0?Math.Min(iconWidth,max):iconWidth);
                }
            }
            return Math.Max(0,width);
        }
    }
    private Geometry GetGeometry()
    {
        int width=ButtonsWidth,x=(int)Size.X-width,height=Math.Max(0,(int)Size.Y),sideGap=SideGap;
        int gap=Math.Clamp(GetThemeConstant("buttons_vertical_separation"),0,height);
        int upper=(height-gap)/2,lower=upper+gap;
        return new(new(x,0,width,upper),new(x,lower,width,height-lower),
            new(x,upper,width,gap),new(x-sideGap,0,sideGap,height));
    }

    private readonly LineEdit _entry=new() { Anchors=[0,0,1,1],MouseFilter=MouseFilterEnum.Pass,
        ThemeTypeVariation="SpinBoxInnerLineEdit" };
    private string _format="",_pluralFormat="",_suffix="";
    private bool _typing,_applying;
    private Arrow _hovered,_pressed;
    public SpinBox()
    {
        AddChild(_entry);
        Changed += () => { if (!_typing) WriteValue(); };
        _entry.FocusEntered+=()=>{if(Editable){_typing=true;WriteValue();if(SelectAllOnFocus)_entry.SelectAll();}};
        _entry.FocusExited+=()=>{_typing=false;Apply();};
        _entry.TextChanged+=OnTextChanged;
        _entry.TextSubmitted+=_=>{_typing=false;Apply();};
        MouseExited+=()=>SetArrow(ref _hovered,Arrow.None);
        VisibilityChanged+=()=>
        {
            if(IsVisibleInTree())return;
            SetArrow(ref _hovered,Arrow.None);
            SetArrow(ref _pressed,Arrow.None);
        };
        WriteValue();
    }
    public LineEdit GetLineEdit()=>_entry;
    public bool Editable
    {
        get=>_entry.Editable;
        set
        {
            if(Editable==value)return;
            _entry.Editable=value;
            _entry.FocusMode=value?FocusModeEnum.All:FocusModeEnum.None;
            if(!value){_hovered=Arrow.None;_pressed=Arrow.None;}
            QueueRedraw();
        }
    }
    public bool SelectAllOnFocus {get=>_entry.SelectAllOnFocus;set=>_entry.SelectAllOnFocus=value;}
    public HorizontalAlignment Alignment {get=>_entry.Alignment;set=>_entry.Alignment=value;}
    public bool UpdateOnTextChanged {get;set;}
    public double CustomArrowStep {get;set;}
    public string Format {get=>_format;set{_format=value;WriteValue();}}
    public string Suffix {get=>_suffix;set{_suffix=value??"";WriteValue();}}
    public string PluralFormat {get=>_pluralFormat;set{_pluralFormat=value;WriteValue();}}
    // The runtime does not yet load Godot translation catalogs.
    public AutoTranslateModeEnum FormatAutoTranslateMode {get;set;}=AutoTranslateModeEnum.Disabled;
    internal override Vector2 Intrinsic
    {
        get
        {
            float side=ButtonsWidth+SideGap;
            // Arrange the inner editor using the same width as drawing and hit-testing.
            _entry.Offsets[2]=-side;
            return _entry.GetCombinedMinimumSize()+new Vector2(side,0);
        }
    }
    public void Apply()
    {
        if(TryNumber(_entry.Text,out double value))
        {try{_applying=true;Value=value;}finally{_applying=false;}}
        WriteValue();
    }
    private void OnTextChanged(string text)
    {
        _typing=true;
        if(!UpdateOnTextChanged||!TryNumber(text,out double value))return;
        int caret=_entry.CaretColumn;
        try{_applying=true;Value=value;}finally{_applying=false;}
        string shown=FormatValue();
        if(!_entry.Text.Equals(shown,StringComparison.Ordinal)){_entry.Text=shown;_entry.CaretColumn=caret;}
    }
    protected override void OnValueStored()
    {
        if(!_applying)WriteValue();
        QueueRedraw();
    }
    private string FormatValue()
    {
        double fraction=Step-Math.Truncate(Step);
        int decimals=Step<1e-13?16:0;
        for(int i=0;Step>=1e-13&&i<10;i++)
            if(fraction>=.9999*Math.Pow(.1,i)){decimals=i;break;}
        string result = SpinBoxFormatting.Fixed(Value, decimals);
        if (decimals == 0) return result;
        int end = result.Length;
        while (result[end - 1] == '0' && result[end - 2] != '.') end--;
        return result[..end];
    }
    private void WriteValue()
    {
        string formatted=FormatValue();
        if(!_typing)
        {
            if(_format.Length!=0)formatted=SpinBoxFormatting.Apply(_format,_pluralFormat,formatted,Value);
            else if(_suffix.Length!=0)formatted+=" "+_suffix;
        }
        if(_entry.Text==formatted)return;
        _entry.Text=formatted;
        _entry.CaretColumn=Math.Min(_entry.Text.Length,formatted.Length);
    }
    private bool TryNumber(string text,out double number)
    {
        text=text.Trim();
        return double.TryParse(text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&double.IsFinite(number);
    }
    private void SetArrow(ref Arrow field,Arrow value)
    {
        if(field==value)return;
        field=value;
        QueueRedraw();
    }
    public override void _GuiInput(InputEvent @event)
    {
        if(!Editable||@event is not InputEventMouse mouse)return;
        Arrow arrow=GetGeometry().At(mouse.Position);
        if(mouse is InputEventMouseMotion)
        {
            SetArrow(ref _hovered,arrow);
            // A focus reset can discard release events; recover on the next motion.
            if((mouse.ButtonMask&MouseButtonMask.Left)==0)SetArrow(ref _pressed,Arrow.None);
            return;
        }
        if(mouse is not InputEventMouseButton button)return;
        if(!button.Pressed)
        {
            if(button.ButtonIndex==MouseButton.Left)SetArrow(ref _pressed,Arrow.None);
            return;
        }
        if(button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if(_entry.HasFocus()&&_typing)
            {Value+=Step*(button.ButtonIndex==MouseButton.WheelUp?1:-1)*button.Factor;AcceptEvent();}
            return;
        }
        if(arrow==Arrow.None||button.ButtonIndex is not (MouseButton.Left or MouseButton.Right))return;
        _entry.GrabFocus();
        bool up=arrow==Arrow.Up;
        if(button.ButtonIndex==MouseButton.Right)Value=up?MaxValue:MinValue;
        else
        {
            SetArrow(ref _pressed,arrow);
            Value+=(up?1:-1)*(CustomArrowStep!=0?CustomArrowStep:Step);
        }
        AcceptEvent();
    }
    private SpinBoxTheme.State StateFor(Arrow arrow)
    {
        if(!Editable||(arrow==Arrow.Up?!AllowGreater&&Value==MaxValue:!AllowLesser&&Value==MinValue))
            return SpinBoxTheme.State.Disabled;
        if(_pressed==arrow)return SpinBoxTheme.State.Pressed;
        return _hovered==arrow?SpinBoxTheme.State.Hover:SpinBoxTheme.State.Normal;
    }
    private void DrawSection(string key,Rect2 bounds)
    {
        if(FindStyleBox(key) is {} style)DrawStyleBox(style,bounds);
    }
    private static Vector2 Center(Rect2 rect,Vector2 size)=>rect.Position+
        new Vector2((int)(rect.Size.X-size.X)/2,(int)(rect.Size.Y-size.Y)/2);
    private void DrawArrow(Rect2 bounds,SpinBoxTheme.Keys keys,SpinBoxTheme.Keys normal)
    {
        if(!bounds.HasArea())return;
        var tint=FindThemeColor(keys.Tint)??GetThemeColor(normal.Tint);
        var icon=FindThemeIcon(keys.Icon)??FindThemeIcon(normal.Icon);
        if(icon is null)return;
        var size=icon.GetSize();
        int max=IconMaxWidth;
        if(max>0&&size.X>max)
            size=new(max,MathF.Round(size.Y*max/size.X,MidpointRounding.AwayFromZero));
        DrawTextureRect(icon,new(Center(bounds,size),size),false,tint);
    }
    public override void _Draw()
    {
        var geometry=GetGeometry();
        var up=SpinBoxTheme.Get(true,StateFor(Arrow.Up));
        var down=SpinBoxTheme.Get(false,StateFor(Arrow.Down));
        DrawSection(SpinBoxTheme.ButtonSeparator,geometry.Between);
        DrawSection(SpinBoxTheme.FieldSeparator,geometry.FieldSeparator);
        DrawSection(up.Background,geometry.Up);
        DrawSection(down.Background,geometry.Down);
        if(FindThemeIcon(SpinBoxTheme.CombinedIcon) is {} combined&&combined.GetSize()!=Vector2.Zero)
        {
            var area=new Rect2(geometry.Up.Position,new(geometry.Up.Size.X,geometry.Down.End.Y));
            DrawTexture(combined,Center(area,combined.GetSize()));
            return;
        }
        DrawArrow(geometry.Up,up,SpinBoxTheme.Get(true,SpinBoxTheme.State.Normal));
        DrawArrow(geometry.Down,down,SpinBoxTheme.Get(false,SpinBoxTheme.State.Normal));
    }
}
