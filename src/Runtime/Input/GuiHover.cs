using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private Vector2? _hoverWindowPoint;
    private nint _cursorHost;
    private readonly List<Control> _hovered=[];
    private readonly List<Control> _nextHover=[];
    private (ulong Owner,long Shared,long Local) _hoverLayout;
    private long _hoverTree=-1;
    private bool _updatingHover,_hoverPending;
    private Control? _pendingHoverControl;
    private SubViewport? _pendingHoverViewport;

    private void UpdateCursorShape()
    {
        if(_tree is not {} tree)return;
        var captured=_subPointer?.Viewport is {} view&&_subGestures.TryGetValue(view,out var gesture)
            ?gesture.MouseFocus:null;
        var target=captured??Gesture.MouseFocus??_hovered.LastOrDefault();
        var window=_pointerChild?.Node??tree.Root;
        var host=_pointerChild?.Handle??_rootGpu;
        var shape=target is null?Input.CursorShape.Arrow:(Input.CursorShape)target.MouseDefaultCursorShape;
        // SDL's active cursor is shared. A window's last shape is not evidence
        // that its cursor is still applied after crossing another window.
        if(window.ApplyCursorShape(shape,force:host!=_cursorHost))_cursorHost=host;
    }

    private void TrackHover(Vector2 point)
    {
        // Keep the stationary pointer in window points so a DPI change can remap it.
        _hoverWindowPoint=point;
        RefreshHover(force:true);
    }
    private void ClearHover()
    {
        _hoverWindowPoint=null;
        _hoverSubviewContainer=null;
        UpdateHover(null);
        ResetTooltip();
    }
    private void RefreshHover(bool force=false)
    {
        if(_hoverWindowPoint is not {} windowPoint||_tree is null)return;
        var layout=Control.LayoutStamp(_activeChild?.Node??_tree.Root);
        long tree=_tree.Revision;
        if(!force&&layout==_hoverLayout&&tree==_hoverTree)return;
        _hoverLayout=layout;_hoverTree=tree;
        var point=WindowToCanvas(windowPoint);
        InputViewport.MousePosition=point;
        var hit=HitMouse(point);
        var container=hit as SubViewportContainer;
        if(TrySubview(container,out var sub,out var transform)&&sub.GetVisibleRect().HasPoint(transform*point))
        {
            sub.MousePosition=transform*point;
            _hoverSubviewContainer=container;
            InSubview(sub,()=>UpdateHover(HitMouse(sub.MousePosition)));
        }
        else
        {
            _hoverSubviewContainer=null;
            UpdateHover(hit);
        }
    }
    private void UpdateHover(Control? target)
    {
        // Signals may synchronously inject a pointer event or hide a container.
        // Coalesce pending requests rather than letting them mutate both lists
        // during the current transition.
        _pendingHoverControl=target;
        _pendingHoverViewport=_inputSubview;
        _hoverPending=true;
        if(_updatingHover)return;
        _updatingHover=true;
        try
        {
            while(_hoverPending)
            {
                var control=_pendingHoverControl;
                var viewport=_pendingHoverViewport;
                _hoverPending=false;
                _pendingHoverControl=null;_pendingHoverViewport=null;
                var previous=_inputSubview;
                _inputSubview=viewport;
                try{ApplyHover(control);}
                finally{_inputSubview=previous;}
            }
        }
        finally
        {
            _updatingHover=false;_hoverPending=false;
            _pendingHoverControl=null;_pendingHoverViewport=null;
        }
    }

    private void ApplyHover(Control? target)
    {
        _nextHover.Clear();
        for(var current=target;current is not null;current=current.Parent as Control)
        {
            if(current.GetMouseFilterWithOverride()!=Control.MouseFilterEnum.Ignore)_nextHover.Add(current);
            if(current.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop)break;
        }
        _nextHover.Reverse();
        int shared=0;
        while(shared<_hovered.Count&&shared<_nextHover.Count&&_hovered[shared]==_nextHover[shared])shared++;
        for(int i=_hovered.Count-1;i>=shared;i--)
        {
            var control=_hovered[i];
            _hovered.RemoveAt(i);
            control.NotifyMouseOver(false);
            if(_hoverPending)return;
        }
        for(int i=shared;i<_nextHover.Count&&!_hoverPending;i++)
        {
            var control=_nextHover[i];
            if(!control.IsInsideTree()||!control.IsVisibleInTree())continue;
            _hovered.Add(control);control.NotifyMouseOver(true);
        }
    }
}
