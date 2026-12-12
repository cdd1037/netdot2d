using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private sealed class ChildWindow(Window node,ChildWindow? owner)
    {
        public Window Node {get;}=node;
        public ChildWindow? Owner {get;}=owner;
        public bool Shown;
        public int Depth=owner is null?0:owner.Depth+1;
        public UiFocus Focus {get;}=new([]);
        public nint Handle;
        public uint Id;
        public int Width,Height,PointsX,PointsY;
        public Action? ResizeForContentScale;
        public CanvasSurface Surface;
        public WindowPixels Pixels=new(Vector2.One);
    }
    private readonly Dictionary<Window,ChildWindow> _childWindows=[];
    private readonly Dictionary<uint,ChildWindow> _childIds=[];
    private readonly Queue<nint> _releasedWindows=[];
    private ChildWindow? _activeChild,_keyboardChild,_pointerChild;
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
        child.Focus.Rebind(_nodes.OfType<Control>().Where(c=>c.NativeWindowOwner()==window).ToArray());
        window.FocusOwner=()=>child.Focus.Focused is { } c&&c.IsVisibleInTree()&&c.IsInsideTree()?c:null;
        window.HoveredControl=()=>_pointerChild==child?_hovered.LastOrDefault(c=>c.IsInsideTree()&&c.IsVisibleInTree()):null;
        if(!live)return;
        child.ResizeForContentScale=()=>
        {
            if(child.Handle!=0)UpdateChildSize(child,child.Width,child.Height,child.PointsX,child.PointsY);
        };
        window.ContentScaleChanged+=child.ResizeForContentScale;
        window.NativeVisibilityChanged=_=>RefreshChildVisibility(child);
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
        bool wantsAlpha=node.Transparent&&Environment.GetEnvironmentVariable("NETDOT2D_VULKAN_WINDOW_ALPHA")!="0";
        bool useAlpha=wantsAlpha&&Native.BridgeContract.SupportsVulkanWindowAlpha();
        if(wantsAlpha&&!useAlpha)
            GD.PushWarning($"{node.Name}: Vulkan native window alpha is unavailable in this bridge; using opaque output.");
        var parent=child.Owner?.Handle??_rootGpu;
        child.Handle=useAlpha
            ?Gpu.s2_open_alpha_child(parent,node.Title,position.X,position.Y,size.X,size.Y,node.Borderless?1:0)
            :Gpu.s2_open_child(parent,node.Title,position.X,position.Y,size.X,size.Y,node.Borderless?1:0);
        if(child.Handle==0)throw Gpu.Fail("create child window");
        var backend=new SdlWindow(child.Handle,_assets);
        node.Backend=backend;
        node.ApplyNativeFlags();
        if(node.Exclusive&&node.Transient&&!backend.SetModal(true))
            GD.PushWarning($"{node.Name}: native modality unavailable; using engine input modality.");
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
        if(Gpu.s2_child_visible(child.Handle,visible?1:0)==0)throw Gpu.Fail(visible?"show child":"hide child");
        child.Shown=visible;
        _tree?.SetNativeModal(child.Node,visible&&child.Node.Exclusive&&child.Node.Transient);
        if(!visible)
        {
            if(child.Focus.Focused is {} old)child.Focus.Clear(old);
            ForgetNativeFocus(child.Node);
            if(_keyboardChild==child)_keyboardChild=null;
            if(_pointerChild==child){_pointerChild=null;ClearHover();}
        }
    }
    private void UpdateChildSize(ChildWindow child,int w,int h,int pointsX,int pointsY)
    {
        if(w is <1 or >4096||h is <1 or >4096||pointsX<1||pointsY<1)return;
        var node=child.Node;
        var mode=node.ContentScaleMode==Window.ContentScaleModeEnum.CanvasItems&&node.ContentScaleSize is {X:>0,Y:>0}
            ?new NetDot2D.Pack.CanvasRecord(node.ContentScaleAspect==Window.ContentScaleAspectEnum.Keep,
                node.ContentScaleAspect==Window.ContentScaleAspectEnum.Expand):null;
        var next=mode is null?new CanvasSurface(new(pointsX,pointsY),0,0,w,h):
            CanvasSurface.Fit(mode,node.ContentScaleSize.X,node.ContentScaleSize.Y,w,h);
        next=next with {LogicalSize=next.LogicalSize/node.ContentScaleFactor};
        if(child.Width==w&&child.Height==h&&child.PointsX==pointsX&&child.PointsY==pointsY&&child.Surface==next)return;
        if((child.Width!=w||child.Height!=h)&&Gpu.s2_resize(child.Handle,w,h)==0)throw Gpu.Fail("resize child");
        child.Width=w;child.Height=h;child.PointsX=pointsX;child.PointsY=pointsY;
        child.Pixels=WindowPixels.Measure(w,h,pointsX,pointsY);child.Surface=next;
        node.NativeCanvasSize=next.LogicalSize;
        SetStretch(node,next,child.Pixels);
        Control.InvalidateLayout();
        node.EmitSizeChanged();
    }
    private void UnregisterChild(Window window)
    {
        if(!_childWindows.TryGetValue(window,out var child))return;
        foreach(var nested in _childWindows.Values.Where(x=>x.Owner==child).ToArray())UnregisterChild(nested.Node);
        _childWindows.Remove(window);
        _childIds.Remove(child.Id);
        _tree?.SetNativeModal(window,false);
        ForgetNativeFocus(window);
        if(_keyboardChild==child)_keyboardChild=null;
        if(_pointerChild==child){_pointerChild=null;ClearHover();}
        window.FocusOwner=null;window.HoveredControl=null;window.NativeCanvasSize=null;
        if(child.ResizeForContentScale is {} resize)window.ContentScaleChanged-=resize;
        window.NativeRaiseRequested=null;window.NativeVisibilityChanged=null;window.NativeBorderChanged=null;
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
