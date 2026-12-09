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
    protected override Vector2 UnstyledButtonPadding=>new(12,0);
    internal override void DrawBuiltIn()
    {
        if(Text.Length==0||FindThemeFont() is not {} font)return;
        int px=GetThemeFontSize("font_size");
        var content=ButtonContentArea(UnstyledButtonPadding);
        var offset=content.Position;
        var room=content.Size;
        var inset=CaptionIconInsets(room);offset.X+=inset.X;room.X-=inset.X+inset.Y;
        if(room.X<=0)return;
        float y=offset.Y+(room.Y-font.GetHeight(px))/2+font.GetAscent(px);
        var caption=CaptionFit.Trim(font,Text.Replace('\n',' ').Replace('\r',' '),px,room.X,TextOverrunBehavior);
        DrawString(font,new(offset.X,y),caption,Alignment,room.X,px,
            Disabled?FindThemeColor("font_disabled_color")??new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
    }
}
