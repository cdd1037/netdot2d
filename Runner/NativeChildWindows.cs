using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private sealed class ChildWindow(Window node)
    {
        public Window Node {get;}=node;
        public UiFocus Focus {get;}=new([]);
        public nint Handle;
        public uint Id;
        public int Width,Height;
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
        if(window.GetChildren().Any(child=>child is not Control)||
            Walk(window).Skip(1).Any(node=>!IsNativeUi(node)))
            throw new NotSupportedException($"{window.Name}: native child windows support Control trees only");
        var child=new ChildWindow(window);
        _childWindows.Add(window,child);
        child.Focus.Rebind(_nodes.OfType<Control>().Where(c=>c.NativeWindowOwner()==window).ToArray());
        window.FocusOwner=()=>child.Focus.Focused is { } c&&c.IsVisibleInTree()&&c.IsInsideTree()?c:null;
        window.HoveredControl=()=>_pointerChild==child?_hovered.LastOrDefault(c=>c.IsInsideTree()&&c.IsVisibleInTree()):null;
        if(!live)return;
        window.NativeVisibilityChanged=visible=>SetChildVisible(child,visible);
        window.NativeBorderChanged=bordered=>
        {
            if(child.Handle!=0&&Gpu.s2_child_bordered(child.Handle,bordered?1:0)==0)throw Gpu.Fail("child border");
        };
        window.NativeRaiseRequested=()=>
        {
            if(child.Handle!=0&&Gpu.s2_child_raise(child.Handle)==0)throw Gpu.Fail("raise child");
        };
        if(window.Visible)SetChildVisible(child,true);
        static IEnumerable<Node> Walk(Node n)
        {
            yield return n;
            foreach(var c in n.GetChildren())foreach(var item in Walk(c))yield return item;
        }
    }
    private void SetChildVisible(ChildWindow child,bool visible)
    {
        if(child.Handle==0)
        {
            if(!visible)return;
            var node=child.Node;var size=node.Size;var position=node.Position;
            child.Handle=Gpu.s2_open_child(_rootGpu,node.Title,position.X,position.Y,size.X,size.Y,node.Borderless?1:0);
            if(child.Handle==0)throw Gpu.Fail("create child window");
            var backend=new SdlWindow(child.Handle,_assets);
            node.Backend=backend;
            child.Id=(uint)backend.Id;
            _childIds.Add(child.Id,child);
            Gpu.s2_window_extent(child.Handle,out var pixelsX,out var pixelsY,out var pointsX,out var pointsY);
            UpdateChildSize(child,pixelsX,pixelsY,pointsX,pointsY);
        }
        if(Gpu.s2_child_visible(child.Handle,visible?1:0)==0)throw Gpu.Fail(visible?"show child":"hide child");
        if(!visible)
        {
            if(child.Focus.Focused is {} old)child.Focus.Clear(old);
            if(_keyboardChild==child)_keyboardChild=null;
            if(_pointerChild==child){_pointerChild=null;ClearHover();}
        }
    }
    private void UpdateChildSize(ChildWindow child,int w,int h,int pointsX,int pointsY)
    {
        if(w is <1 or >4096||h is <1 or >4096||pointsX<1||pointsY<1)return;
        if(child.Width==w&&child.Height==h&&child.Surface.LogicalSize==new Vector2(pointsX,pointsY))return;
        if(Gpu.s2_resize(child.Handle,w,h)==0)throw Gpu.Fail("resize child");
        child.Width=w;child.Height=h;
        child.Pixels=WindowPixels.Measure(w,h,pointsX,pointsY);
        child.Surface=new(new(pointsX,pointsY),0,0,w,h);
        Control.InvalidateLayout();
        child.Node.EmitSizeChanged();
    }
    private void UnregisterChild(Window window)
    {
        if(!_childWindows.Remove(window,out var child))return;
        _childIds.Remove(child.Id);
        if(_keyboardChild==child)_keyboardChild=null;
        if(_pointerChild==child){_pointerChild=null;ClearHover();}
        window.FocusOwner=null;window.HoveredControl=null;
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
        var previous=(_gpu,_surface,_windowPixels,_activeChild);
        _activeChild=child;_gpu=child.Handle;_surface=child.Surface;_windowPixels=child.Pixels;
#if NETDOT2D_TEXT
        if(_text is {} text)text.RasterScale=_surface.TextScale;
#endif
        try{action();}
        finally
        {
            (_gpu,_surface,_windowPixels,_activeChild)=previous;
#if NETDOT2D_TEXT
            if(_text is {} textAfter)textAfter.RasterScale=_surface.TextScale;
#endif
        }
    }
    private void PaintChildren()
    {
        foreach(var child in _childWindows.Values.ToArray())
            if(child.Handle!=0&&child.Node.Visible&&child.Width>0&&_childWindows.ContainsKey(child.Node))
                InChild(child,()=>Paint(null));
    }
    private void DisposeChildren()
    {
        foreach(var node in _childWindows.Keys.ToArray())UnregisterChild(node);
        DrainReleasedWindows();
    }
}
