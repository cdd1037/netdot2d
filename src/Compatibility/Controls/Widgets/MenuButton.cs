namespace Godot;

public class MenuButton:Button
{
    internal override bool UsesHostCaption=>false;
    private readonly PopupMenu _popup=new();
    public bool SwitchOnHover {get;set;}
    public MenuButton()
    {
        Flat=true;
        ToggleMode=true;
        FocusMode=FocusModeEnum.Accessibility;
        ActionMode=ActionModeEnum.Press;
        _popup.ThemeParent=this;
        _popup.VisibilityChanged+=()=>SetPressedNoSignal(_popup.IsPopupVisible);
        VisibilityChanged+=()=>{if(!IsVisibleInTree())_popup.ClosePopup(false);};
        Pressed+=()=>
        {
            if(_popup.IsPopupVisible)_popup.ClosePopup(pointer:PressedByPointer);
            else if(!OpenPopup(PressedByPointer,PressedByPointer&&ActionMode==ActionModeEnum.Press))SetPressedNoSignal(false);
        };
    }
    public PopupMenu GetPopup()=>_popup;
    public void ShowPopup()=>OpenPopup(false);
    internal bool CanSwitchFrom(MenuButton active)=>this!=active&&SwitchOnHover&&active.SwitchOnHover&&!Disabled&&
        (active.Parent?.IsAncestorOf(this)==true||Parent?.IsAncestorOf(active.GetPopup())==true);
    internal bool OpenPopup(bool mouse,bool openingPress=false)=>
        !Disabled&&IsVisibleInTree()&&_popup.Open(this,-1,mouse,openingPress);
    public override void _ExitTree()=>_popup.ClosePopup(false);
    protected override Vector2 UnstyledButtonPadding=>new(12,0);
    protected override Vector2 CaptionFallbackPadding=>UnstyledButtonPadding;
}
