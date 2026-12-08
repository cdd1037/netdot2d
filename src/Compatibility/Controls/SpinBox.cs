using System.Globalization;

namespace Godot;

/// <summary>A numeric range with an editable single-line value and separate step controls.</summary>
public class SpinBox:Range
{
    private const float ButtonsWidth=20;
    private readonly LineEdit _entry=new() { Anchors=[0,0,1,1],Offsets=[0,0,-ButtonsWidth,0],
        MouseFilter=MouseFilterEnum.Pass };
    private string _prefix="",_suffix="";
    private bool _typing,_applying;
    public SpinBox()
    {
        AddChild(_entry);
        _entry.FocusEntered+=()=>{if(Editable){_typing=true;WriteValue();if(SelectAllOnFocus)_entry.SelectAll();}};
        _entry.FocusExited+=()=>{_typing=false;Apply();};
        _entry.TextChanged+=OnTextChanged;
        _entry.TextSubmitted+=_=>{_typing=false;Apply();};
        WriteValue();
    }
    public LineEdit GetLineEdit()=>_entry;
    public bool Editable {get=>_entry.Editable;set{_entry.Editable=value;_entry.FocusMode=value?FocusModeEnum.All:FocusModeEnum.None;QueueRedraw();}}
    public bool SelectAllOnFocus {get=>_entry.SelectAllOnFocus;set=>_entry.SelectAllOnFocus=value;}
    public HorizontalAlignment Alignment {get=>_entry.Alignment;set=>_entry.Alignment=value;}
    public bool UpdateOnTextChanged {get;set;}
    public double CustomArrowStep {get;set;}
    public string Prefix {get=>_prefix;set{_prefix=value;WriteValue();}}
    public string Suffix {get=>_suffix;set{_suffix=value;WriteValue();}}
    internal override Vector2 Intrinsic=>_entry.Intrinsic+new Vector2(ButtonsWidth,0);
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
    private string FormatValue()=>Value.ToString("0.##########",CultureInfo.InvariantCulture);
    private void WriteValue()
    {
        string formatted=FormatValue();
        if(!_typing)
        {
            if(_prefix.Length>0)formatted=_prefix+" "+formatted;
            if(_suffix.Length>0)formatted+=" "+_suffix;
        }
        if(_entry.Text==formatted)return;
        _entry.Text=formatted;
        _entry.CaretColumn=Math.Min(_entry.Text.Length,formatted.Length);
    }
    private bool TryNumber(string text,out double number)
    {
        text=text.Trim();
        if(_prefix.Length>0&&text.StartsWith(_prefix,StringComparison.Ordinal))text=text[_prefix.Length..].TrimStart();
        if(_suffix.Length>0&&text.EndsWith(_suffix,StringComparison.Ordinal))text=text[..^_suffix.Length].TrimEnd();
        return double.TryParse(text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&double.IsFinite(number);
    }
    public override void _GuiInput(InputEvent @event)
    {
        if(!Editable||@event is not InputEventMouseButton {Pressed:true} mouse)return;
        if(mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if(_entry.HasFocus()&&_typing)
            {Value+=Step*(mouse.ButtonIndex==MouseButton.WheelUp?1:-1)*mouse.Factor;AcceptEvent();}
            return;
        }
        if(mouse.Position.X<Size.X-ButtonsWidth)return;
        if(mouse.ButtonIndex is not (MouseButton.Left or MouseButton.Right))return;
        _entry.GrabFocus();
        bool up=mouse.Position.Y<Size.Y/2;
        if(mouse.ButtonIndex==MouseButton.Right)Value=up?MaxValue:MinValue;
        else Value+=(up?1:-1)*(CustomArrowStep!=0?CustomArrowStep:Step);
        AcceptEvent();
    }
    public override void _Draw()
    {
        float left=Size.X-ButtonsWidth,half=Size.Y/2;
        DrawRect(new(left,0,ButtonsWidth,half),new Color(.2f,.2f,.2f));
        DrawRect(new(left,half,ButtonsWidth,half),new Color(.18f,.18f,.18f));
        Arrow(half/2,true);Arrow(half*1.5f,false);
        void Arrow(float center,bool up)
        {
            bool enabled=Editable&&(up?AllowGreater||Value<MaxValue:AllowLesser||Value>MinValue);
            var tint=enabled?new Color(.8f,.8f,.8f):new Color(.38f,.38f,.38f);
            for(int y=0;y<4;y++)
            {
                int radius=up?y:3-y;
                DrawRect(new(left+10-radius,center-2+y,2*radius+1,1),tint);
            }
        }
    }
}
