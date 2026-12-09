namespace Godot;

public sealed class UiFocus(IReadOnlyList<Control> controls)
{
    private IReadOnlyList<Control> _controls=controls;
    internal void Rebind(IReadOnlyList<Control> next)
    {
        _controls=next;
        if(Focused is {} focused&&!next.Contains(focused))Clear(focused);
        Attach();
    }
    public Control? Focused {get;private set;}
    internal bool FocusHidden {get;private set;}
    public void Attach(){foreach(var c in _controls)c.UiFocus=this;}
    public void Retain(Control? c){if(c is not null&&_controls.Contains(c))Focused=c;}
    internal void Clear(Control c)
    {
        if(Focused!=c)return;
        Focused=null;FocusHidden=false;c._Focus(false);
    }
    public void Set(Control c,bool allowDisabled=false,bool hideFocus=false)
    {
        if(c.FocusMode==Control.FocusModeEnum.None||!c.IsVisibleInTree()||!c.CanProcess()||c.GetTree()?.AllowsModalInput(c)==false||
            !allowDisabled&&c is BaseButton {Disabled:true})return;
        FocusHidden=hideFocus;
        if(c==Focused)return;
        var old=Focused;Focused=c;old?._Focus(false);c._Focus(true);
        if(Focused==c)c.GetViewport()?.NotifyGuiFocusChanged(c);
        for(var p=c.Parent;p is not null;p=p.Parent)
            if(p is ScrollContainer {FollowFocus:true} scroll)scroll.EnsureControlVisible(c);
    }
    public void Tab(bool reverse)
    {
        var candidates=_controls.Where(c=>c.FocusMode==Control.FocusModeEnum.All&&c.IsVisibleInTree()&&c.CanProcess()&&c.GetTree()?.AllowsModalInput(c)!=false&&c is not BaseButton {Disabled:true}).ToArray();
        if(candidates.Length==0)return;
        int i=Array.IndexOf(candidates,Focused);
        Set(candidates[i<0?(reverse?candidates.Length-1:0):
            (i+(reverse?-1:1)+candidates.Length)%candidates.Length]);
    }
}
