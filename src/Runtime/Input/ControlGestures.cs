using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private sealed class GuiGesture
    {
        internal Control? MouseFocus;
        internal MouseButtonMask Buttons;
        internal BaseButton? Armed,KeyArmed;
        internal Action? KeyFocusExit;
        internal (Godot.Key Logical,Godot.Key Physical) ArmedKey;
        internal Slider? Slider;
        internal LineEdit? ClearEdit;
        internal ScrollPress? Scroll;
    }
    private readonly GuiGesture _windowGesture=new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SubViewport,GuiGesture> _subGestures=new();
    // Native windows still share the physical pointer; explicit offscreen
    // injections must not redirect or release the active gesture of another view.
    private GuiGesture Gesture=>(_inputSubview??_activeViewport?.Node) is {} view
        ?_subGestures.GetValue(view,static _=>new()):_windowGesture;

    private void CancelGuiGesture(GuiGesture gesture)
    {
        var key=TakeKeyPress(gesture);
        CancelPointerGesture(gesture);
        key?.EmitUp(false);
    }

    private void CancelPointerGesture(GuiGesture gesture,bool silentButton=false)
    {
        var focus=gesture.MouseFocus;
        gesture.MouseFocus=null;gesture.Buttons=0;
        EndLeft(default,false,gesture,silentButton);
        CancelControlPointerGesture(focus);
    }

    private static void CancelControlPointerGesture(Control? focus)
    {
        for(var control=focus;control is not null;control=control.Parent as Control)
            control.CancelPointerGesture();
    }

    private static bool ContainsGuiOwner(Node branch,Node? node)=>
        node is not null&&(ReferenceEquals(node,branch)||branch.IsAncestorOf(node));

    private void CancelGuiBranchGesture(GuiGesture gesture,Node branch,SceneTree.GuiInterruption cause,SubViewport? view=null)
    {
        bool Owns(Node? node)=>cause==SceneTree.GuiInterruption.ButtonDisabled?ReferenceEquals(node,branch):ContainsGuiOwner(branch,node);
        var key=Owns(gesture.KeyArmed)?TakeKeyPress(gesture):null;
        var focus=gesture.MouseFocus;
        if(Owns(focus)||Owns(gesture.Armed)||Owns(gesture.Slider)||Owns(gesture.ClearEdit)||
            Owns(gesture.Scroll?.Owner)||Owns(gesture.Scroll?.Bar))
        {
            if(view is null)SuppressForwardedRelease(focus?.GetViewport(),gesture.Buttons);
            else if(_subPointer?.Viewport==view)DropForwardedPointer();
            CancelPointerGesture(gesture,silentButton:cause!=SceneTree.GuiInterruption.InputDisabled);
        }
        key?.EmitUp(false);
    }

    private void CancelGuiBranch(Node branch,SceneTree.GuiInterruption cause)
    {
        if(cause!=SceneTree.GuiInterruption.ButtonDisabled&&_subPointer is {} capture&&
            (ContainsGuiOwner(branch,capture.Container)||ContainsGuiOwner(branch,capture.Viewport)))
            DropForwardedPointer();

        CancelGuiBranchGesture(_windowGesture,branch,cause);
        if(branch.GetViewport() is SubViewport localView)
        {
            if(_subGestures.TryGetValue(localView,out var gesture))CancelGuiBranchGesture(gesture,branch,cause,localView);
        }
        else if(cause!=SceneTree.GuiInterruption.ButtonDisabled&&branch.GetChildCount(includeInternal:true)!=0)
            foreach(var (view,gesture) in _subGestures)CancelGuiBranchGesture(gesture,branch,cause,view);
        if(cause==SceneTree.GuiInterruption.ButtonDisabled)return;
        if(_tree?.ActivePopup is {} popup&&(ContainsGuiOwner(branch,popup)||ContainsGuiOwner(branch,popup.Anchor)))
            popup.CancelPointerGesture();
        if(ContainsGuiOwner(branch,_dragPress?.Target))_dragPress=null;
        if(ContainsGuiOwner(branch,_guiDragSource))FinishGuiDrag();
        if(ContainsGuiOwner(branch,_hoverSubviewContainer))DropBranchHover();
        else foreach(var control in _hovered)
            if(ContainsGuiOwner(branch,control)){DropBranchHover();break;}
    }

    private void DropBranchHover()
    {
        // Keep the physical position so layout/scene refresh can pick the
        // newly exposed control without waiting for a mouse motion event.
        _hoverSubviewContainer=null;_hoverTree=-1;
        UpdateHover(null);
        ResetTooltip();
    }
    private void CancelGuiGesture()=>CancelGuiGesture(Gesture);

    private bool BeginLeft(Control target,Vector2 point)
    {
        if(target is ScrollContainer scroll)return BeginScrollBar(scroll,point);
        if(target is ScrollBar bar)return BeginStandaloneBar(bar,point);
        if(target is LineEdit line&&line.BeginClearPress(point)){Gesture.ClearEdit=line;return true;}
        if(target.BuiltInPointerDown(point))return true;
        if(target is BaseButton {Disabled:false} button)
        {
            Gesture.Armed=button;button.EmitDown(pointer:true);return true;
        }
        if(target is Slider {Editable:true} slider)
        {
            Gesture.Slider=slider;slider.BeginDrag(point.X,point.Y);return true;
        }
        return false;
    }
    private bool EndLeft(Vector2 point,bool activate)
        =>EndLeft(point,activate,Gesture);

    private bool EndLeft(Vector2 point,bool activate,GuiGesture gesture,bool silentButton=false)
    {
        var button=gesture.Armed;var slider=gesture.Slider;var scroll=gesture.Scroll;var line=gesture.ClearEdit;
        bool owned=button is not null||slider is not null||scroll is not null||line is not null;
        gesture.Armed=null;gesture.Scroll=null;gesture.Slider=null;gesture.ClearEdit=null;
        line?.EndClearPress(point,activate&&line.IsInsideTree()&&line.IsVisibleInTree()&&line.CanProcess());
        if(scroll is {Part:ScrollPart.Grab,Owner:{} owner})owner.EndScrollGesture();
        if(silentButton)button?.CancelPointerPress();
        else if(button is not null)button.EmitUp(activate&&InputViewport.GetVisibleRect().HasPoint(point)&&button.IsVisibleInTree()&&button.CanProcess()&&button.HasVisiblePoint(point.X,point.Y));
        if(slider is {Editable:true})slider.EndDrag();
        return owned;
    }
    private bool SliderKey(InputEventKey key)
    {
        if(_focus.Focused is not Slider {Editable:true} s||!s.IsVisibleInTree()||!s.CanProcess())return false;
        int move=key.IsActionPressed(s.Vertical?"ui_up":"ui_right",allowEcho:true,exactMatch:true)?1:
            key.IsActionPressed(s.Vertical?"ui_down":"ui_left",allowEcho:true,exactMatch:true)?-1:0;
        if(move==0)return false;
        s.Value+=move*s.Step;return true;
    }
}
