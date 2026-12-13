namespace Godot;

public sealed class UiFocus(IReadOnlyList<Control> controls)
{
    private IReadOnlyList<Control> _controls=controls;
    internal IReadOnlyList<Control> Controls=>_controls;
    internal Action? PrepareNavigation {get;set;}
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
    internal bool SetFocusHidden(bool hidden)
    {
        if(Focused is not {} control||FocusHidden==hidden)return false;
        FocusHidden=hidden;control.QueueRedraw();return true;
    }
    public void Set(Control c,bool allowDisabled=false,bool hideFocus=false)
    {
        if(!CanSet(c,allowDisabled))return;
        if(c==Focused){SetFocusHidden(hideFocus);return;}
        var viewport=c.GetViewport();
        // As in Godot, release the old owner before committing the requested
        // owner. An exit handler may grab another control on this same stack.
        if(Focused is {} old)Clear(old);
        if(c.GetViewport()!=viewport||!CanSet(c,allowDisabled))return;
        if(c==Focused){SetFocusHidden(hideFocus);return;}
        Focused=c;FocusHidden=hideFocus;
        viewport?.NotifyGuiFocusChanged(c);
        if(Focused!=c)return;
        c._Focus(true);
        if(Focused!=c)return;
        for(var p=c.Parent;p is not null;p=p.Parent)
            if(p is ScrollContainer {FollowFocus:true} scroll)
            {
                PrepareNavigation?.Invoke();
                scroll.EnsureControlVisible(c);
            }
    }
    private static bool CanSet(Control c,bool allowDisabled)=>
        c.CanTakeGuiFocus&&c.IsVisibleInTree()&&c.CanProcess()&&c.GetTree()?.AllowsModalInput(c)!=false&&
        (allowDisabled||c is not BaseButton {Disabled:true});
    internal Control? FindNeighbor(Control from,Side side)
    {
        PrepareNavigation?.Invoke();
        HashSet<Control>? seen=null;
        while(from.GetFocusNeighbor(side) is {IsEmpty:false} path)
        {
            seen??=new(){from};
            if(from.GetNodeOrNull<Control>(path.Path) is not {} next||!_controls.Contains(next)||!seen.Add(next))return null;
            if(IsFocusable(next)&&next.CanTakeGuiFocus)return next;
            from=next;
        }

        Vector2 direction=side switch {Side.Left=>new(-1,0),Side.Top=>new(0,-1),
            Side.Right=>new(1,0),Side.Bottom=>new(0,1),_=>throw new ArgumentOutOfRangeException(nameof(side))};
        var center=from.GetGlobalTransform()*(from.Size*.5f);
        var start=from.GetGlobalTransform()*new Vector2(
            from.Size.X*(.5f+direction.X*.5f),from.Size.Y*(.5f+direction.Y*.5f));
        Control? best=null;
        float bestScore=0,bestAlignment=float.PositiveInfinity;
        Span<Vector2> corners=stackalloc Vector2[4];
        foreach(var candidate in _controls)
        {
            if(candidate==from||candidate.FocusMode!=Control.FocusModeEnum.All||!IsFocusable(candidate)||
                candidate is Container&&candidate.IsAncestorOf(from))continue;
            var size=candidate.Size;
            if(size.X<=0||size.Y<=0)continue;
            var transform=candidate.GetGlobalTransform();
            corners[0]=transform*Vector2.Zero;corners[1]=transform*new Vector2(size.X,0);
            corners[2]=transform*size;corners[3]=transform*new Vector2(0,size.Y);
            float score=0;
            for(int i=0;i<4;i++)
            {
                var a=corners[i];var edge=corners[(i+1)&3]-a;
                float lengthSquared=LengthSquared(edge);
                if(lengthSquared==0)continue;
                var ray=direction+new Vector2(-edge.Y,edge.X)/MathF.Sqrt(lengthSquared);
                float determinant=Cross(edge,ray);
                if(MathF.Abs(determinant)<1e-6f)continue;
                var hit=a+edge*Math.Clamp(Cross(start-a,ray)/determinant,0,1)-start;
                float distance=LengthSquared(hit);
                score=MathF.Max(score,distance<1e-12f?1:Dot(direction,hit)/distance);
            }
            float alignment=MathF.Abs(Cross(direction,transform*(size*.5f)-center));
            if(score>bestScore||score>0&&score==bestScore&&alignment<bestAlignment)
            {best=candidate;bestScore=score;bestAlignment=alignment;}
        }
        return best;
    }

    private static float Dot(Vector2 a,Vector2 b)=>a.X*b.X+a.Y*b.Y;
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static float LengthSquared(Vector2 value)=>Dot(value,value);
    private static bool IsFocusable(Control c)=>c.IsVisibleInTree()&&c.CanProcess()&&c.GetTree()?.AllowsModalInput(c)!=false;
    public void Tab(bool reverse)
    {
        PrepareNavigation?.Invoke();
        int start=reverse?_controls.Count-1:0,end=reverse?-1:_controls.Count,step=reverse?-1:1;
        Control? first=null;
        bool passedFocus=Focused is null;
        for(int i=start;i!=end;i+=step)
        {
            var candidate=_controls[i];
            if(candidate.FocusMode!=Control.FocusModeEnum.All||!IsFocusable(candidate)||candidate is BaseButton {Disabled:true})continue;
            first??=candidate;
            if(passedFocus){Set(candidate);return;}
            if(candidate==Focused)passedFocus=true;
        }
        if(first is not null)Set(first);
    }
}
