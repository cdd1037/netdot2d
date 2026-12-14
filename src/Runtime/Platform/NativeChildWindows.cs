using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private sealed class ChildWindow(Window node,ChildWindow? owner)
    {
        public Window Node {get;}=node;
        public ChildWindow? Owner {get;}=owner;
        public bool Shown,Removing,RequestedModal,RelationshipApplied;
        public long ModalOrder;
        public nint NativeOwner;
        public int Depth=owner is null?0:owner.Depth+1;
        public UiFocus Focus {get;}=new([]);
        public nint Handle;
        public uint Id;
        public int Width,Height,PointsX,PointsY;
        public long LayoutRevision=-1;
        public Action? ResizeForContentScale;
        public CanvasSurface Surface;
        public WindowPixels Pixels=new(Vector2.One);
    }
    private readonly Dictionary<Window,ChildWindow> _childWindows=[];
    private readonly Dictionary<uint,ChildWindow> _childIds=[];
    private readonly Queue<nint> _releasedWindows=[];
    private long _childModalOrder;
    private ChildWindow? _activeChild,_keyboardChild,_pointerChild,_closingFocusedChild;
    private Viewport InputViewport=>_inputSubview??(Viewport?)_activeChild?.Node??_tree!.Root;
    private UiFocus _focus=>_inputSubview?.InputFocus??_activeChild?.Focus??_mainFocus;
    private bool InCurrentSurface(Node node)=>node.GetViewport()==(_activeViewport?.Node??InputViewport);
    private static bool IsNativeUi(Node node)=>node is Control or Godot.Timer or AnimationPlayer or AnimationTree||
        node is not (CanvasItem or CanvasLayer or Viewport or AudioStreamPlayer);

    private void RegisterChild(Window window,bool live)
    {
        if(window.GetChildren().Any(child=>child is not (Control or Window))||
            Walk(window).Skip(1).Any(node=>node is not Window {UsesNativeSurface:true}&&!IsNativeUi(node)))
            throw new NotSupportedException($"{window.Name}: native child windows support Control trees only");
        var owner=window.Parent?.NativeWindowOwner() is {} parent?_childWindows.GetValueOrDefault(parent):null;
        var child=new ChildWindow(window,owner);
        _childWindows.Add(window,child);
        child.Focus.PrepareNavigation=_mainFocus.PrepareNavigation;
        window.FocusOwner=()=>child.Focus.Focused is { } c&&c.IsVisibleInTree()&&c.IsInsideTree()?c:null;
        window.HoveredControl=()=>_pointerChild==child?_hovered.LastOrDefault(c=>c.IsInsideTree()&&c.IsVisibleInTree()):null;
        if(!live)return;
        child.ResizeForContentScale=()=>
        {
            if(child.Handle!=0)UpdateChildSize(child,child.Width,child.Height,child.PointsX,child.PointsY);
        };
        window.ContentScaleChanged+=child.ResizeForContentScale;
        window.NativeVisibilityChanged=_=>RefreshChildVisibility(child);
        window.NativeRelationshipChanged=()=>SyncChildRelationship(child,activate:true);
        window.NativeBorderChanged=bordered=>
        {
            if(child.Handle!=0&&Gpu.s2_child_bordered(child.Handle,bordered?1:0)==0)throw Gpu.Fail("child border");
        };
        window.NativeRaiseRequested=()=>
        {
            if(child.Handle!=0&&Gpu.s2_child_raise(child.Handle)==0)throw Gpu.Fail("raise child");
        };
        RefreshChildVisibility(child);
        static IEnumerable<Node> Walk(Node n)
        {
            yield return n;
            foreach(var c in n.GetChildren())
            {
                if(c is Window {UsesNativeSurface:true})yield return c;
                else foreach(var item in Walk(c))yield return item;
            }
        }
    }
    private void RefreshChildVisibility(ChildWindow child,bool? ownerShown=null)
    {
        var descendants=_childWindows.Values.Where(x=>x.Owner==child).ToArray();
        bool visible=child.Node.Visible&&(ownerShown??child.Owner?.Shown??true);
        if(visible)SetChildVisible(child,true);
        foreach(var nested in descendants)RefreshChildVisibility(nested,visible);
        if(!visible)SetChildVisible(child,false);
    }
    private void CreateChildWindow(ChildWindow child)
    {
        var node=child.Node;var size=node.Size;var position=node.Position;
        bool wantsAlpha=node.Transparent&&Environment.GetEnvironmentVariable("NETDOT2D_NATIVE_WINDOW_ALPHA")!="0"&&
            (_packBackend!=NetDot2D.Pack.PackGpuBackend.Vulkan||Environment.GetEnvironmentVariable("NETDOT2D_VULKAN_WINDOW_ALPHA")!="0");
        bool useAlpha=wantsAlpha&&Native.BridgeContract.SupportsNativeWindowAlpha((int)_packBackend);
        if(wantsAlpha&&!useAlpha)
            GD.PushWarning($"{node.Name}: Native window alpha is unavailable in this bridge; using opaque output.");
        var parent=ChildNativeOwner(child);
        child.Handle=useAlpha
            ?Gpu.s2_open_alpha_child(_rootGpu,parent,node.Title,position.X,position.Y,size.X,size.Y,node.Borderless?1:0)
            :Gpu.s2_open_child(_rootGpu,parent,node.Title,position.X,position.Y,size.X,size.Y,node.Borderless?1:0);
        if(child.Handle==0)throw Gpu.Fail("create child window");
        var backend=new SdlWindow(child.Handle,_assets,NativeWindowFrame);
        node.Backend=backend;
        node.ApplyNativeFlags();
        child.NativeOwner=parent;
        child.RelationshipApplied=true;
        node.UpdateDpi(backend.ScreenScale(node.CurrentScreen));
        child.Id=(uint)backend.Id;
        _childIds.Add(child.Id,child);
        Gpu.s2_window_extent(child.Handle,out var pixelsX,out var pixelsY,out var pointsX,out var pointsY);
        UpdateChildSize(child,pixelsX,pixelsY,pointsX,pointsY);
    }
    private void SetChildVisible(ChildWindow child,bool visible)
    {
        if(child.Shown==visible)return;
        if(child.Handle==0)
        {
            if(!visible)return;
            CreateChildWindow(child);
        }
        // Sample the actual native focus before hiding, not the last event we
        // happened to dispatch. An inactive window must not pull focus back.
        bool returnFocus=!visible&&child.Node.Transient&&child.Node.Backend?.Focused==true;
        if(visible)
        {
            child.Shown=true;
            SyncChildRelationship(child,activate:true);
            if(Gpu.s2_child_visible(child.Handle,1)==0)throw Gpu.Fail("show child");
        }
        else
        {
            if(Gpu.s2_child_visible(child.Handle,0)==0)throw Gpu.Fail("hide child");
            child.Shown=false;
            SyncChildRelationship(child,activate:false);
        }
        if(!visible)
        {
            if(child.Focus.Focused is {} old)child.Focus.Clear(old);
            ForgetNativeFocus(child.Node);
            if(_keyboardChild==child)_keyboardChild=null;
            if(_pointerChild==child){_pointerChild=null;ClearHover();}
            if(returnFocus)_closingFocusedChild=child;
        }
    }
    private nint ChildNativeOwner(ChildWindow child)=>child.Node.Transient?child.Owner?.Handle??_rootGpu:0;

    private void SyncChildRelationship(ChildWindow child,bool activate)
    {
        bool WantsModal(ChildWindow window)=>window.Shown&&!window.Removing&&window.Node.Exclusive&&window.Node.Transient;
        if(activate&&WantsModal(child))child.ModalOrder=++_childModalOrder;
        var siblings=_childWindows.Values.Where(window=>window.Owner==child.Owner).ToArray();
        ChildWindow? selected=null;
        foreach(var window in siblings)
            if(WantsModal(window)&&(selected is null||window.ModalOrder>selected.ModalOrder))
                selected=window;
        if(_tree is {} tree)tree.SetNativeModal(child.Owner?.Node??tree.Root,selected?.Node);

        // A native owner can have one active exclusive child. Disable the old
        // modal before enabling another, or Win32 can re-enable the owner.
        foreach(var window in siblings)
            if(window!=child&&window!=selected&&(window.RequestedModal||!window.RelationshipApplied))
                ApplyChildRelationship(window,false);
        if(child!=selected)ApplyChildRelationship(child,false);
        if(selected is not null)ApplyChildRelationship(selected,true);
    }

    private void ApplyChildRelationship(ChildWindow child,bool modal)
    {
        if(child.Handle==0)return;
        var parent=ChildNativeOwner(child);
        bool unchanged=child.NativeOwner==parent&&child.RequestedModal==modal;
        if(unchanged&&child.RelationshipApplied)return;
        bool applied=child.Node.Backend is SdlWindow backend&&backend.SetRelationship(parent,modal);
        if(!applied&&(child.RelationshipApplied||!unchanged))
            GD.PushWarning($"{child.Node.Name}: native window relationship unavailable; using engine input modality.");
        // Keep desired state even on failure, but retry any unconfirmed change
        // on the next lifecycle transition. SDL may have changed some flags.
        child.NativeOwner=parent;
        child.RequestedModal=modal;
        child.RelationshipApplied=applied;
    }

    private void RestoreChildOwnerFocus()
    {
        var closed=_closingFocusedChild;
        _closingFocusedChild=null;
        if(closed is null||closed.Shown||_nativeQuit||_tree is not {} tree||tree.IsDisposed||tree.QuitRequested)return;
        // Hiding can already restore focus (or activate another game window)
        // synchronously. Leave that decision intact and rely on OS events.
        if(tree.Root.Backend?.Focused==true)return;
        foreach(var window in _childWindows.Values)
            if(window.Shown&&!window.Removing&&window.Node.IsDialogBranchVisible()&&window.Node.Backend?.Focused==true)return;

        // If an entire branch is going away, don't focus an owner that's
        // itself hidden or being removed. Never bypass a remaining modal.
        var owner=closed.Owner;
        while(owner!=null&&(!owner.Shown||owner.Removing||owner.Node.ExitingTree||!owner.Node.Visible||
              owner.Node.IsQueuedForDeletion()||!owner.Node.IsDialogBranchVisible()))owner=owner.Owner;
        var target=owner?.Node??tree.Root;
        // Native focus is on the surface, not on its embedded controls.
        // An embedded modal needs that surface focused to receive input.
        if(target.GetTree()==tree&&target.Visible&&!target.Unfocusable&&!tree.IsNativeModalBlocked(target)&&
            target.Backend is SdlWindow backend&&backend.Mode!=Window.ModeEnum.Minimized)
            backend.RestoreFocus();
    }
    private void UpdateChildSize(ChildWindow child,int w,int h,int pointsX,int pointsY)
    {
        if(w<1||h<1||pointsX<1||pointsY<1)return;
        var node=child.Node;
        var next=CanvasSurface.ForWindow(node,w,h,pointsX,pointsY);
        if(child.Width==w&&child.Height==h&&child.PointsX==pointsX&&child.PointsY==pointsY&&child.Surface==next)return;
        if((child.Width!=w||child.Height!=h)&&Gpu.s2_resize(child.Handle,w,h)==0)throw Gpu.Fail($"resize child to {w}×{h}");
        child.Width=w;child.Height=h;child.PointsX=pointsX;child.PointsY=pointsY;
        child.Pixels=WindowPixels.Measure(w,h,pointsX,pointsY);child.Surface=next;
        node.NativeCanvasSize=next.LogicalSize;
        node.StretchTransform=next.WindowTransform(child.Pixels);
        Control.InvalidateLayout(node);
        node.EmitSizeChanged();
    }
    private void UnregisterChild(Window window)
    {
        if(!_childWindows.TryGetValue(window,out var child)||child.Removing)return;
        child.Removing=true;
        foreach(var nested in _childWindows.Values.Where(x=>x.Owner==child).ToArray())UnregisterChild(nested.Node);
        // Hide before detaching so SDL releases native modality before a focus
        // hand-off. The GPU resources are still retired at the frame boundary.
        SetChildVisible(child,false);
        _childWindows.Remove(window);
        _childIds.Remove(child.Id);
        window.FocusOwner=null;window.HoveredControl=null;window.NativeCanvasSize=null;
        if(child.ResizeForContentScale is {} resize)window.ContentScaleChanged-=resize;
        window.NativeRaiseRequested=null;window.NativeVisibilityChanged=null;window.NativeBorderChanged=null;window.NativeRelationshipChanged=null;
        if(child.Handle!=0)
        {
            var title=window.Title;var size=window.Size;var position=window.Position;
            window.Backend=null;window.Title=title;window.Size=size;window.Position=position;
            _releasedWindows.Enqueue(child.Handle);
        }
    }
    private void DrainReleasedWindows()
    {
        while(_releasedWindows.TryDequeue(out var handle))
        {
            if(_textInputHost==handle)StopTextInput();
            Gpu.s2_close(handle);
            // The native close resets SDL's active cursor even for a different window.
            _cursorHost=0;
        }
    }
    private void InChild(ChildWindow? child,Action action)
    {
        if(child is null){action();return;}
        using var surface=new SurfaceScope(this,child.Handle,child.Surface,child.Pixels,child,null);
        action();
    }
    private void PaintChildren()
    {
        foreach(var child in _childWindows.Values.ToArray())
            if(child.Handle!=0&&child.Shown&&child.Width>0&&_childWindows.ContainsKey(child.Node))
            {
                Gpu.s2_target_transparent(child.Handle,child.Node.TransparentBg?1:0);
                InChild(child,()=>Paint(null));
            }
    }
    private void DisposeChildren()
    {
        foreach(var child in _childWindows.Values.OrderByDescending(x=>x.Depth).ToArray())UnregisterChild(child.Node);
        DrainReleasedWindows();
    }
}
