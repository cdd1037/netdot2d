namespace Godot;

public class MenuButton:Button
{
    internal override bool UsesHostCaption=>false;
    private readonly PopupMenu _popup=new();
    public bool SwitchOnHover {get;set;}
    public MenuButton()
    {
        _popup.ThemeParent=this;Pressed+=ShowPopup;
        MouseEntered+=()=>
        {
            if(SwitchOnHover&&!Disabled&&Tree?.ActivePopup?.Anchor is MenuButton other&&
                other!=this&&other.SwitchOnHover&&other.Parent==Parent)
                _popup.Open(this,-1,true);
        };
    }
    public PopupMenu GetPopup()=>_popup;
    public void ShowPopup()
    {
        if(!Disabled&&IsVisibleInTree())_popup.Open(this,-1,PressedByPointer);
    }
    public override void _ExitTree()=>_popup.ClosePopup(false);
    internal override Vector2 Intrinsic=>new(44,28);
    internal override void DrawBuiltIn()
    {
        if(Text.Length==0||FindThemeFont() is not {} font)return;
        int px=GetThemeFontSize("font_size");
        float y=(Size.Y-font.GetHeight(px))/2+font.GetAscent(px);
        DrawString(font,new(6,y),Text.Replace("\n"," ").Replace("\r"," "),width:Math.Max(1,Size.X-12),
            fontSize:px,modulate:Disabled?FindThemeColor("font_disabled_color")??new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
    }
}
